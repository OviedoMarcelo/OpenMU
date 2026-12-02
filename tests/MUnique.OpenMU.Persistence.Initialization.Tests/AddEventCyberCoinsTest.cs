// <copyright file="AddEventCyberCoinsTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Tests;

using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.PlugIns.EventCyberCoins;
using MUnique.OpenMU.Persistence.Initialization.Updates;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests the updates which configure the Cyber Coins for events and the limit of connections per IP address.
/// </summary>
[TestFixture]
internal class AddEventCyberCoinsTest
{
    private GameConfiguration _gameConfiguration = null!;

    /// <summary>
    /// Creates a season 6 database and applies the updates twice, like an admin who installs them again.
    /// </summary>
    [OneTimeSetUp]
    public async Task SetUpAsync()
    {
        var contextProvider = new InMemoryPersistenceContextProvider();
        var dataInitialization = new VersionSeasonSix.DataInitialization(contextProvider, new NullLoggerFactory());
        await dataInitialization.CreateInitialDataAsync(1, true).ConfigureAwait(false);

        var context = contextProvider.CreateNewContext();
        this._gameConfiguration = (await context.GetAsync<GameConfiguration>().ConfigureAwait(false)).First();
        for (var i = 0; i < 2; i++)
        {
            await new AddEventCyberCoinsPlugIn().ApplyUpdateAsync(context, this._gameConfiguration).ConfigureAwait(false);
            await new LimitConnectionsPerIpPlugIn().ApplyUpdateAsync(context, this._gameConfiguration).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Tests that the plugin is active once, with the daily limit and the mini games.
    /// </summary>
    [Test]
    public void ThePlugInIsActiveWithItsLimitAndMiniGames()
    {
        var plugInConfiguration = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(EventCyberCoinsPlugIn).GUID);
        Assert.That(plugInConfiguration.IsActive, Is.True);

        var json = JsonNode.Parse(plugInConfiguration.CustomConfiguration!)!;
        Assert.That((int)json[nameof(EventCyberCoinsConfiguration.DailyLimit)]!, Is.EqualTo(100));
        var miniGames = Values(json[nameof(EventCyberCoinsConfiguration.MiniGames)]!).Select(m => ((int)m![nameof(EventCyberCoinsMiniGame.MiniGameType)]!, (int)m[nameof(EventCyberCoinsMiniGame.Coins)]!));
        Assert.That(miniGames, Is.EqualTo(new[] { ((int)MiniGameType.BloodCastle, 10), ((int)MiniGameType.DevilSquare, 5), ((int)MiniGameType.ChaosCastle, 25), ((int)MiniGameType.Doppelganger, 10) }));
    }

    /// <summary>
    /// Tests that the monsters reference the monster definitions of the database which exist.
    /// </summary>
    [Test]
    public void TheMonstersReferenceTheirDefinitions()
    {
        var json = JsonNode.Parse(this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(EventCyberCoinsPlugIn).GUID).CustomConfiguration!)!;
        var monsters = Values(json[nameof(EventCyberCoinsConfiguration.Monsters)]!).ToList();
        var expected = AddEventCyberCoinsPlugIn.Monsters
            .Select(m => this._gameConfiguration.Monsters.FirstOrDefault(d => d.Number == m.Number))
            .OfType<MonsterDefinition>()
            .Select(d => d.GetId().ToString())
            .ToList();

        Assert.That(expected, Has.Count.GreaterThanOrEqualTo(7), "The golden bosses, Red Dragon, White Wizard and Nightmare exist in a new database.");
        Assert.That(monsters.Select(m => (string)m![nameof(EventCyberCoinsMonster.Monster)]!["$ref"]!), Is.EqualTo(expected));
    }

    /// <summary>
    /// Tests that the limit of connections per IP address is active with three.
    /// </summary>
    [Test]
    public void ThreeConnectionsPerIpAddress()
    {
        var plugInConfiguration = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MaximumConnectionsPerIpPlugIn).GUID);
        Assert.That(plugInConfiguration.IsActive, Is.True);
        Assert.That(plugInConfiguration.GetConfiguration<MaximumConnectionsPerIpPlugInConfiguration>(null)!.MaximumConnectionsPerIp, Is.EqualTo(3));
    }

    private static IEnumerable<JsonNode?> Values(JsonNode list) => list is JsonObject preserved ? preserved["$values"]!.AsArray() : list.AsArray();
}
