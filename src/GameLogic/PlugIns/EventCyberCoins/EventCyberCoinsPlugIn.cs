// <copyright file="EventCyberCoinsPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.EventCyberCoins;

using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.MiniGames;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.PlugIns.CashShop;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.PlugIns;
using Nito.AsyncEx;

/// <summary>
/// Gives Cyber Coins (the points of the cash shop) for events: mini games, boss encounters and the kills of some monsters,
/// with a daily limit per account. Only active play counts: no bots, no offline leveling and, unless configured, no MU Helper.
/// It needs the cash shop.
/// </summary>
[PlugIn]
[Display(Name = PlugInName, Description = "Da Cyber Coins por eventos (Blood Castle, Devil Square, Chaos Castle, Kanturu, Doppelganger), jefes y monstruos de invasiones, con un tope diario por cuenta. Necesita la tienda de Cyber Coins activa.")]
[Guid("9611F499-A544-4289-A3B2-C52D8B1C3044")]
public class EventCyberCoinsPlugIn :
    IMiniGameEndedPlugIn,
    IBossEncounterEndedPlugIn,
    IAttackableGotKilledPlugIn,
    ISupportCustomConfiguration<EventCyberCoinsConfiguration>,
    ISupportDefaultCustomConfiguration,
    IDisabledByDefault
{
    /// <summary>
    /// The name of the plugin.
    /// </summary>
    public const string PlugInName = "Cyber Coins por eventos";

    /// <summary>
    /// The time zone of Argentina without daylight saving time, in case the system doesn't know it.
    /// </summary>
    private static readonly TimeZoneInfo ArgentinaFallback = TimeZoneInfo.CreateCustomTimeZone("UTC-03", TimeSpan.FromHours(-3), "Argentina", "Argentina");

    private readonly Func<IGameContext, CashShopPlugIn?> _cashShopProvider;
    private readonly ConcurrentDictionary<Guid, AsyncLock> _accountLocks = new();
    private readonly ConcurrentDictionary<Guid, DateTime> _limitMessageDays = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="EventCyberCoinsPlugIn"/> class, which uses the active cash shop of the game.
    /// </summary>
    public EventCyberCoinsPlugIn()
        : this(CashShopPlugIn.GetActivePlugIn)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="EventCyberCoinsPlugIn"/> class.
    /// </summary>
    /// <remarks>
    /// It's internal on purpose: the plugin manager must only see the parameterless constructor.
    /// </remarks>
    /// <param name="cashShopProvider">The function which returns the cash shop of a game.</param>
    internal EventCyberCoinsPlugIn(Func<IGameContext, CashShopPlugIn?> cashShopProvider)
    {
        this._cashShopProvider = cashShopProvider;
    }

    /// <inheritdoc />
    public EventCyberCoinsConfiguration? Configuration { get; set; }

    /// <summary>
    /// Gets or sets the function which returns the current point in time (UTC). It exists for tests.
    /// </summary>
    internal Func<DateTime> UtcNow { get; set; } = () => DateTime.UtcNow;

    /// <inheritdoc />
    public object CreateDefaultConfig() => EventCyberCoinsConfiguration.Default;

    /// <inheritdoc />
    public async ValueTask MiniGameEndedAsync(MiniGameContext miniGame, ICollection<Player> finishers)
    {
        if (this.Configuration is not { } configuration
            || configuration.MiniGames.FirstOrDefault(e => e.MiniGameType == miniGame.Definition.Type) is not { } entry
            || (entry.RequiresAccomplishment && !miniGame.IsAccomplished))
        {
            return;
        }

        var qualified = finishers.Where(p => miniGame.HasSucceeded(p, entry.RequiredSuccess)).ToList();
        var bonusReceiver = entry.BonusCoins <= 0 ? null : entry.Bonus switch
        {
            EventCyberCoinsBonusReceiver.Winner => qualified.FirstOrDefault(p => miniGame.HasSucceeded(p, MiniGameSuccessFlags.Winner)),
            EventCyberCoinsBonusReceiver.HighestScore => qualified
                .Select(p => (Player: p, Score: miniGame.GetScore(p) ?? 0))
                .Where(s => s.Score > 0)
                .OrderByDescending(s => s.Score)
                .Select(s => s.Player)
                .FirstOrDefault(),
            _ => null,
        };

        var eventName = GetEventName(miniGame.Definition.Type);
        foreach (var player in qualified)
        {
            var coins = entry.Coins + (player == bonusReceiver ? entry.BonusCoins : 0);
            await this.GiveAsync(player, coins, eventName).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async ValueTask BossEncounterEndedAsync(string encounterName, bool isDefeated, IReadOnlyCollection<Player> participants)
    {
        if (!isDefeated || this.Configuration?.GetBossEncounter(encounterName) is not { } entry)
        {
            return;
        }

        // The participants are ordered by their damage; a player who doesn't count keeps its place.
        var rank = 0;
        foreach (var player in participants)
        {
            rank++;
            await this.GiveAsync(player, entry.ParticipationCoins + entry.GetPlaceCoins(rank), encounterName).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async ValueTask AttackableGotKilledAsync(IAttackable killed, IAttacker? killer)
    {
        if (killed is not Monster { SummonedBy: null } monster
            || this.Configuration is not { } configuration
            || RewardEligibility.GetCreditedPlayer(killer) is not { } creditedPlayer)
        {
            return;
        }

        var number = monster.Definition.Number;
        foreach (var entry in configuration.Monsters.Where(m => m.Coins > 0 && m.Monster?.Number == number))
        {
            IEnumerable<Player> receivers = [creditedPlayer];
            if (entry.AllPlayersOnMap)
            {
                var map = monster.CurrentMap;
                receivers = (await creditedPlayer.GameContext.GetPlayersAsync().ConfigureAwait(false)).Where(p => p.CurrentMap == map).ToList();
            }

            foreach (var player in receivers)
            {
                await this.GiveAsync(player, entry.Coins, monster.Definition.Designation).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Gets the start of the day (at midnight in the time zone) of a point in time.
    /// </summary>
    /// <param name="utcNow">The point in time (UTC).</param>
    /// <param name="timeZone">The time zone.</param>
    /// <returns>The start of the day, in UTC.</returns>
    internal static DateTime GetDayStartUtc(DateTime utcNow, TimeZoneInfo timeZone)
    {
        var localDate = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc), timeZone).Date;
        return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(localDate, DateTimeKind.Unspecified), timeZone);
    }

    /// <summary>
    /// Gets the time zone of a configuration: the configured one, otherwise Argentina.
    /// </summary>
    /// <param name="timeZoneId">The id of the configured time zone.</param>
    /// <returns>The time zone.</returns>
    internal static TimeZoneInfo GetTimeZone(string? timeZoneId)
    {
        foreach (var id in new[] { timeZoneId, EventCyberCoinsConfiguration.ArgentinaTimeZoneId })
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                continue;
            }

            try
            {
                // FindSystemTimeZoneById accepts both IANA and Windows ids on all platforms.
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
                // Try the next one.
            }
        }

        return ArgentinaFallback;
    }

    private static string GetEventName(MiniGameType type) => type switch
    {
        MiniGameType.BloodCastle => "Blood Castle",
        MiniGameType.DevilSquare => "Devil Square",
        MiniGameType.ChaosCastle => "Chaos Castle",
        MiniGameType.IllusionTemple => "Illusion Temple",
        MiniGameType.ImperialGuardian => "Imperial Guardian",
        _ => type.ToString(),
    };

    private static string Format(string template, params object?[] args)
    {
        try
        {
            return string.Format(CultureInfo.InvariantCulture, template, args);
        }
        catch (FormatException)
        {
            // A misconfigured message shouldn't break the rewards.
            return template;
        }
    }

    /// <summary>
    /// Gives coins to the account of a player, as far as its daily limit allows it, and tells the player.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="coins">The coins.</param>
    /// <param name="eventName">The name of the event, which is shown and saved as comment of the transaction.</param>
    private async ValueTask GiveAsync(Player player, int coins, string eventName)
    {
        if (coins <= 0
            || this.Configuration is not { } configuration
            || !RewardEligibility.IsActivePlay(player, configuration.CountMuHelperActivity)
            || player.Account?.GetId() is not { } accountId
            || accountId == Guid.Empty)
        {
            return;
        }

        if (this._cashShopProvider(player.GameContext) is not { } cashShop)
        {
            player.Logger.LogDebug("No Cyber Coins for {event}: the cash shop is not active.", eventName);
            return;
        }

        try
        {
            long granted = coins;
            var showLimitReached = false;
            using (await this._accountLocks.GetOrAdd(accountId, _ => new AsyncLock()).LockAsync().ConfigureAwait(false))
            {
                if (configuration.DailyLimit > 0)
                {
                    var dayStart = GetDayStartUtc(this.UtcNow(), GetTimeZone(configuration.TimeZoneId));
                    var receivedToday = await cashShop.Repository.GetPointsAddedSinceAsync(accountId, EventCyberCoinsConfiguration.Reason, dayStart).ConfigureAwait(false);
                    var remaining = Math.Max(0, configuration.DailyLimit - receivedToday);
                    if (granted >= remaining)
                    {
                        granted = remaining;
                        showLimitReached = this._limitMessageDays.TryGetValue(accountId, out var shownDay) is false || shownDay != dayStart;
                        this._limitMessageDays[accountId] = dayStart;
                    }
                }

                if (granted > 0
                    && await cashShop.AddPointsAsync(player.GameContext, accountId, granted, EventCyberCoinsConfiguration.Reason, eventName).ConfigureAwait(false) is null)
                {
                    return;
                }
            }

            if (granted > 0)
            {
                player.Logger.LogInformation("Account {accountId} got {coins} Cyber Coins for {event}.", accountId, granted, eventName);
                var message = Format(configuration.Message, granted, eventName);
                await player.InvokeViewPlugInAsync<IShowMessagePlugIn>(p => p.ShowMessageAsync(message, MessageType.GoldenCenter)).ConfigureAwait(false);
            }

            if (showLimitReached)
            {
                await player.ShowBlueMessageAsync(Format(configuration.DailyLimitReachedMessage, configuration.DailyLimit)).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            player.Logger.LogError(ex, "Couldn't give {coins} Cyber Coins for {event}.", coins, eventName);
        }
    }
}
