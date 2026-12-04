// <copyright file="VipPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.Vip;

using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.PlugIns.EventCyberCoins;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.Progression;
using MUnique.OpenMU.PlugIns;
using Nito.AsyncEx;

/// <summary>
/// The VIP of an account, which is bought for a time in the cash shop (products of the type VIP):
/// more experience, a discount in the cash shop and the premium rewards of the season pass.
/// </summary>
[PlugIn]
[Display(Name = "VIP", Description = "Cuentas VIP por tiempo (se compran en la tienda con productos de tipo VIP): más experiencia, descuento en la tienda y los premios premium del pase de temporada. Comprar de nuevo suma el tiempo al que queda.")]
[Guid("6C3E9A47-1D2B-4F85-A0E6-9B7D4C2F1A38")]
public class VipPlugIn : IPlayerStateChangedPlugIn, IExperienceCalculationPlugIn, ISupportCustomConfiguration<VipConfiguration>, ISupportDefaultCustomConfiguration, IDisabledByDefault
{
    private static readonly InMemoryProgressionRepository FallbackRepository = new();

    private static readonly ConditionalWeakTable<Player, VipState> States = new();

    private readonly IProgressionRepository? _repository;

    private readonly ConcurrentDictionary<Guid, AsyncLock> _accountLocks = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="VipPlugIn"/> class.
    /// </summary>
    public VipPlugIn()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="VipPlugIn"/> class.
    /// </summary>
    /// <param name="repository">The repository.</param>
    internal VipPlugIn(IProgressionRepository repository)
    {
        this._repository = repository;
    }

    /// <summary>
    /// Gets or sets the configuration.
    /// </summary>
    public VipConfiguration? Configuration { get; set; }

    /// <summary>
    /// Gets or sets the function which returns the current point in time (UTC). Tests replace it.
    /// </summary>
    internal Func<DateTime> UtcNow { get; set; } = () => DateTime.UtcNow;

    private IProgressionRepository Repository => this._repository ?? ProgressionRepositoryRegistry.Current ?? FallbackRepository;

    /// <summary>
    /// Gets the active VIP plugin of the game.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <returns>The plugin; <c>null</c>, if it's not active.</returns>
    public static VipPlugIn? GetActivePlugIn(IGameContext gameContext)
    {
        return gameContext.PlugInManager.GetActivePlugInsOf<IPlayerStateChangedPlugIn>().OfType<VipPlugIn>().FirstOrDefault();
    }

    /// <summary>
    /// Determines whether the account of the player gets the premium rewards of the season pass because it's VIP.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns><c>true</c>, if the VIP includes the premium pass and the account is VIP now.</returns>
    public static bool HasSeasonPassPremium(Player player)
    {
        return GetActivePlugIn(player.GameContext) is { Configuration.IncludesSeasonPassPremium: true } plugIn
               && plugIn.IsVip(player);
    }

    /// <inheritdoc />
    public object CreateDefaultConfig() => new VipConfiguration();

    /// <summary>
    /// Determines whether the account of the player is VIP now, as far as it's known already.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns><c>true</c>, if the account is VIP now.</returns>
    public bool IsVip(Player player)
    {
        return States.TryGetValue(player, out var state) && state.EndUtc > this.UtcNow();
    }

    /// <summary>
    /// Gets the end of the VIP of the account of the player, and loads it when it's not known yet.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns>The end (UTC); <c>null</c>, if the account never was VIP or it couldn't be loaded.</returns>
    public async ValueTask<DateTime?> GetEndAsync(Player player)
    {
        return (await this.GetStateAsync(player).ConfigureAwait(false))?.EndUtc;
    }

    /// <summary>
    /// Gets the price which the player pays in the cash shop.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="price">The normal price.</param>
    /// <returns>The price with the discount, if the account is VIP; otherwise the normal price.</returns>
    public long GetCashShopPrice(Player player, long price)
    {
        var percent = Math.Clamp(this.Configuration?.CashShopDiscountPercent ?? 0, 0, 90);
        if (percent == 0 || price <= 0 || !this.IsVip(player))
        {
            return price;
        }

        return price - (price * percent / 100);
    }

    /// <summary>
    /// Shows the message about the discount which the player got.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="paid">The paid price.</param>
    /// <param name="price">The normal price.</param>
    /// <param name="currency">The name of the currency.</param>
    /// <returns>The task.</returns>
    public async ValueTask ShowDiscountAsync(Player player, long paid, long price, string currency)
    {
        if (this.Configuration?.DiscountMessage is { } template)
        {
            var culture = CultureInfo.GetCultureInfo("es-AR");
            await player.ShowBlueMessageAsync(Format(template, player, $"{paid.ToString("N0", culture)} {currency}", $"{price.ToString("N0", culture)} {currency}")).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Extends the VIP of the account of the player.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="days">The days.</param>
    /// <param name="source">What the VIP comes from, e.g. "cashshop:123". Each source extends the VIP only once.</param>
    /// <returns>The new end (UTC); <c>null</c>, if it couldn't be extended.</returns>
    public async ValueTask<DateTime?> ExtendAsync(Player player, int days, string source)
    {
        if (days <= 0 || player.Account?.GetId() is not { } accountId || accountId == Guid.Empty)
        {
            return null;
        }

        DateTime? end;
        try
        {
            using (await this._accountLocks.GetOrAdd(accountId, _ => new AsyncLock()).LockAsync().ConfigureAwait(false))
            {
                end = await this.Repository.ExtendVipAsync(accountId, TimeSpan.FromDays(days), source, this.UtcNow()).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            player.Logger.LogError(ex, "Couldn't extend the VIP of account {accountId} by {days} days ({source}).", accountId, days, source);
            return null;
        }

        if (end is null)
        {
            player.Logger.LogWarning("The VIP of account {accountId} was extended by {source} already.", accountId, source);
            return null;
        }

        // Every character of the account which is in the game gets it right away.
        var players = new List<Player>();
        await player.GameContext.ForEachPlayerAsync(p =>
        {
            if (p.Account?.GetId() == accountId)
            {
                players.Add(p);
            }

            return Task.CompletedTask;
        }).ConfigureAwait(false);
        players.Add(player);
        foreach (var accountPlayer in players.Distinct())
        {
            States.AddOrUpdate(accountPlayer, new VipState { EndUtc = end });
        }

        player.Logger.LogInformation("Account {accountId} is VIP until {end:u} ({days} days from {source}).", accountId, end, days, source);
        if (this.Configuration?.ActivatedMessage is { } template)
        {
            await player.ShowBlueMessageAsync(Format(template, player, this.FormatTime(end.Value))).ConfigureAwait(false);
        }

        return end;
    }

    /// <summary>
    /// Formats a point in time for the players, in the time zone of the configuration.
    /// </summary>
    /// <param name="utc">The point in time (UTC).</param>
    /// <returns>The text, e.g. "05/01 21:30".</returns>
    public string FormatTime(DateTime utc)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), EventCyberCoinsPlugIn.GetTimeZone(this.Configuration?.TimeZoneId));
        return local.ToString("dd/MM HH:mm", CultureInfo.InvariantCulture);
    }

    /// <inheritdoc />
    public async ValueTask PlayerStateChangedAsync(Player player, State previousState, State currentState)
    {
        if (currentState.IsDisconnectedOrFinished() || currentState == PlayerState.CharacterSelection)
        {
            States.Remove(player);
            return;
        }

        if (currentState != PlayerState.EnteredWorld)
        {
            return;
        }

        // Loaded again, so that a VIP which was bought with another character of the account counts.
        States.Remove(player);
        if (await this.GetEndAsync(player).ConfigureAwait(false) is { } end
            && end > this.UtcNow()
            && this.Configuration?.WelcomeMessage is { } template
            && template.GetTranslation(player.Culture) is { Length: > 0 })
        {
            await player.ShowBlueMessageAsync(Format(template, player, this.FormatTime(end))).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async ValueTask CalculateExperienceAsync(Player player, ExperienceCalculationArgs args)
    {
        if (this.Configuration is not { ExperienceMultiplier: > 1f } configuration)
        {
            return;
        }

        // Offline leveling doesn't enter the world, so the VIP is loaded when it's needed.
        if (await this.GetEndAsync(player).ConfigureAwait(false) is { } end && end > this.UtcNow())
        {
            args.Experience *= configuration.ExperienceMultiplier;
        }
    }

    private static string Format(LocalizedString template, Player player, params object?[] args)
    {
        var text = template.GetTranslation(player.Culture) ?? string.Empty;
        try
        {
            return string.Format(text, args);
        }
        catch (FormatException)
        {
            return text;
        }
    }

    private async ValueTask<VipState?> GetStateAsync(Player player)
    {
        if (States.TryGetValue(player, out var state))
        {
            return state;
        }

        if (player.Account?.GetId() is not { } accountId || accountId == Guid.Empty)
        {
            return null;
        }

        try
        {
            state = new VipState { EndUtc = await this.Repository.GetVipEndAsync(accountId).ConfigureAwait(false) };
        }
        catch (Exception ex)
        {
            player.Logger.LogWarning(ex, "Couldn't load the VIP of account {accountId}.", accountId);
            return null;
        }

        return States.GetValue(player, _ => state);
    }
}
