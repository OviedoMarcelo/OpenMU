// <copyright file="EventCyberCoinsPlugInTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.MiniGames;
using MUnique.OpenMU.GameLogic.PlugIns.CashShop;
using MUnique.OpenMU.GameLogic.PlugIns.EventCyberCoins;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.CashShop;

/// <summary>
/// Tests for the <see cref="EventCyberCoinsPlugIn"/>.
/// </summary>
[TestFixture]
public class EventCyberCoinsPlugInTest
{
    private InMemoryCashShopRepository _repository = null!;
    private EventCyberCoinsPlugIn _plugIn = null!;

    /// <summary>
    /// Sets up the plugin with the default configuration and an in-memory cash shop.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this._repository = new InMemoryCashShopRepository();
        var cashShop = new CashShopPlugIn(this._repository);
        this._plugIn = new EventCyberCoinsPlugIn(_ => cashShop) { Configuration = EventCyberCoinsConfiguration.Default };
    }

    /// <summary>
    /// Tests that an account gets at most the daily limit, and that it's told once when it reaches it.
    /// </summary>
    [Test]
    public async Task DailyLimitIsAppliedPerAccountAsync()
    {
        var player = await CreatePlayerAsync().ConfigureAwait(false);
        var other = await CreatePlayerAsync(player.GameContext).ConfigureAwait(false);

        // The first place of a boss gets 15 + 30 = 45.
        for (var i = 0; i < 4; i++)
        {
            await this._plugIn.BossEncounterEndedAsync("Kundun", true, [player]).ConfigureAwait(false);
        }

        await this._plugIn.BossEncounterEndedAsync("Kundun", true, [other]).ConfigureAwait(false);

        Assert.That(await this.GetPointsAsync(player).ConfigureAwait(false), Is.EqualTo(100));
        Assert.That(await this.GetPointsAsync(other).ConfigureAwait(false), Is.EqualTo(45), "The limit is per account.");
        Assert.That(this._repository.Transactions.Where(t => t.AccountId == player.Account!.GetId()).Select(t => t.Amount), Is.EqualTo(new long[] { 45, 45, 10 }));
        Assert.That(this._repository.Transactions.All(t => t is { Reason: EventCyberCoinsConfiguration.Reason, Comment: "Kundun" }), Is.True);
        Mock.Get(player.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!)
            .Verify(p => p.ShowMessageAsync(It.Is<string>(m => m.Contains("tope diario")), It.IsAny<MessageType>()), Times.Once);
        Mock.Get(player.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!)
            .Verify(p => p.ShowMessageAsync("+45 Cyber Coins (Kundun)", MessageType.GoldenCenter), Times.Exactly(2));
    }

    /// <summary>
    /// Tests that the day of the limit ends at midnight in Argentina.
    /// </summary>
    [Test]
    public void DayStartsAtMidnightInArgentina()
    {
        var argentina = EventCyberCoinsPlugIn.GetTimeZone(null);

        Assert.That(EventCyberCoinsPlugIn.GetDayStartUtc(new DateTime(2026, 12, 2, 2, 59, 0, DateTimeKind.Utc), argentina), Is.EqualTo(new DateTime(2026, 12, 1, 3, 0, 0, DateTimeKind.Utc)));
        Assert.That(EventCyberCoinsPlugIn.GetDayStartUtc(new DateTime(2026, 12, 2, 3, 0, 0, DateTimeKind.Utc), argentina), Is.EqualTo(new DateTime(2026, 12, 2, 3, 0, 0, DateTimeKind.Utc)));
    }

    /// <summary>
    /// Tests that only the winner of Chaos Castle gets coins, and the other finishers nothing.
    /// </summary>
    [Test]
    public async Task ChaosCastleOnlyPaysTheWinnerAsync()
    {
        var winner = await CreatePlayerAsync().ConfigureAwait(false);
        var loser = await CreatePlayerAsync(winner.GameContext).ConfigureAwait(false);
        await using var game = CreateMiniGame(winner.GameContext, MiniGameType.ChaosCastle, winner);

        await this._plugIn.MiniGameEndedAsync(game, [winner, loser]).ConfigureAwait(false);

        Assert.That(await this.GetPointsAsync(winner).ConfigureAwait(false), Is.EqualTo(25));
        Assert.That(await this.GetPointsAsync(loser).ConfigureAwait(false), Is.EqualTo(0));
        Mock.Get(winner.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!)
            .Verify(p => p.ShowMessageAsync("+25 Cyber Coins (Chaos Castle)", MessageType.GoldenCenter), Times.Once);
    }

    /// <summary>
    /// Tests that Doppelganger only pays when its goal has been accomplished.
    /// </summary>
    [Test]
    public async Task AccomplishmentIsRequiredAsync()
    {
        var player = await CreatePlayerAsync().ConfigureAwait(false);

        // Only the accomplishment is tested here; "Alive" needs the player on the map of a real game.
        this._plugIn.Configuration!.MiniGames.Single(m => m.MiniGameType == MiniGameType.Doppelganger).RequiredSuccess = MiniGameSuccessFlags.None;
        await using var failed = CreateMiniGame(player.GameContext, MiniGameType.Doppelganger, null);
        await using var accomplished = CreateMiniGame(player.GameContext, MiniGameType.Doppelganger, null, isAccomplished: true);

        await this._plugIn.MiniGameEndedAsync(failed, [player]).ConfigureAwait(false);
        Assert.That(await this.GetPointsAsync(player).ConfigureAwait(false), Is.EqualTo(0));

        await this._plugIn.MiniGameEndedAsync(accomplished, [player]).ConfigureAwait(false);
        Assert.That(await this.GetPointsAsync(player).ConfigureAwait(false), Is.EqualTo(10));
    }

    /// <summary>
    /// Tests that the participants of a defeated boss get the coins of their place of the damage, and nothing when the boss retreats.
    /// A player with the MU Helper keeps its place, but gets nothing.
    /// </summary>
    [Test]
    public async Task BossEncounterPaysParticipantsByPlaceAsync()
    {
        var first = await CreatePlayerAsync().ConfigureAwait(false);
        var withHelper = await CreatePlayerAsync(first.GameContext).ConfigureAwait(false);
        withHelper.Attributes!.AddElement(new SimpleElement(1, AggregateType.AddRaw), Stats.IsMuHelperActive);
        var third = await CreatePlayerAsync(first.GameContext).ConfigureAwait(false);
        var fourth = await CreatePlayerAsync(first.GameContext).ConfigureAwait(false);
        Player[] participants = [first, withHelper, third, fourth];

        await this._plugIn.BossEncounterEndedAsync("Coloso de Hielo", false, participants).ConfigureAwait(false);
        Assert.That(this._repository.Transactions, Is.Empty, "A boss which retreats gives nothing.");

        await this._plugIn.BossEncounterEndedAsync("Coloso de Hielo", true, participants).ConfigureAwait(false);
        Assert.That(await this.GetPointsAsync(first).ConfigureAwait(false), Is.EqualTo(45));
        Assert.That(await this.GetPointsAsync(withHelper).ConfigureAwait(false), Is.EqualTo(0));
        Assert.That(await this.GetPointsAsync(third).ConfigureAwait(false), Is.EqualTo(30));
        Assert.That(await this.GetPointsAsync(fourth).ConfigureAwait(false), Is.EqualTo(15));
    }

    /// <summary>
    /// Tests that an encounter with an own entry doesn't use the wildcard.
    /// </summary>
    [Test]
    public async Task BossEncounterWithOwnEntryAsync()
    {
        var player = await CreatePlayerAsync().ConfigureAwait(false);
        this._plugIn.Configuration!.BossEncounters.Add(new EventCyberCoinsBossEncounter { EncounterName = "Vigía", ParticipationCoins = 3 });

        await this._plugIn.BossEncounterEndedAsync("vigía", true, [player]).ConfigureAwait(false);

        Assert.That(await this.GetPointsAsync(player).ConfigureAwait(false), Is.EqualTo(3));
    }

    private static async ValueTask<Player> CreatePlayerAsync(IGameContext? gameContext = null)
    {
        var player = gameContext is null
            ? await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false)
            : await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        player.Account = new Persistence.BasicModel.Account { Id = Guid.NewGuid(), LoginName = "test" + Guid.NewGuid().ToString("N")[..6] };
        await player.PlayerState.TryAdvanceToAsync(PlayerState.EnteredWorld).ConfigureAwait(false);
        return player;
    }

    private static TestMiniGameContext CreateMiniGame(IGameContext gameContext, MiniGameType type, Player? winner, bool isAccomplished = false)
    {
        var mapDefinition = gameContext.Configuration.Maps.First();
        var mapInitializer = new Mock<IMapInitializer>();
        mapInitializer.Setup(i => i.CreateGameMap(It.IsAny<GameMapDefinition>())).Returns(new GameMap(mapDefinition, TimeSpan.FromMinutes(1), 8));
        var definition = new Persistence.BasicModel.MiniGameDefinition
        {
            Type = type,
            Name = type.ToString(),
            Entrance = new Persistence.BasicModel.ExitGate { Map = mapDefinition },
        };

        return new TestMiniGameContext(new MiniGameMapKey(mapDefinition.Number, 1, string.Empty), definition, gameContext, mapInitializer.Object, winner, isAccomplished);
    }

    private ValueTask<long> GetPointsAsync(Player player) => this._repository.GetPointsAsync(player.Account!.GetId());

    /// <summary>
    /// A mini game with a fixed winner and result.
    /// </summary>
    private sealed class TestMiniGameContext : MiniGameContext
    {
        private readonly Player? _winner;
        private readonly bool _isAccomplished;

        public TestMiniGameContext(MiniGameMapKey key, MiniGameDefinition definition, IGameContext gameContext, IMapInitializer mapInitializer, Player? winner, bool isAccomplished)
            : base(key, definition, gameContext, mapInitializer)
        {
            this._winner = winner;
            this._isAccomplished = isAccomplished;
        }

        public override bool IsAccomplished => this._isAccomplished || this._winner is not null;

        protected override Player? Winner => this._winner;
    }
}
