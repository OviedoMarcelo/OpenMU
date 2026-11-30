// <copyright file="GoblinUpgradeFailToZeroTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.ItemCrafting;
using MUnique.OpenMU.Persistence.Initialization.Updates;
using MUnique.OpenMU.Persistence.InMemory;

/// <summary>
/// Tests the update which makes failed +10 to +15 combinations go back to +0.
/// </summary>
[TestFixture]
internal class GoblinUpgradeFailToZeroTest
{
    private List<ItemCrafting> _craftings = null!;

    /// <summary>
    /// Creates a season 6 database and applies the update.
    /// </summary>
    [OneTimeSetUp]
    public async Task SetUpAsync()
    {
        var contextProvider = new InMemoryPersistenceContextProvider();
        var dataInitialization = new VersionSeasonSix.DataInitialization(contextProvider, new NullLoggerFactory());
        await dataInitialization.CreateInitialDataAsync(1, true).ConfigureAwait(false);

        var context = contextProvider.CreateNewContext();
        var gameConfiguration = (await context.GetAsync<GameConfiguration>().ConfigureAwait(false)).First();
        await new GoblinUpgradeFailToZeroPlugIn().ApplyUpdateAsync(context, gameConfiguration).ConfigureAwait(false);

        var goblin = gameConfiguration.Monsters.Single(m => m.NpcWindow == NpcWindow.ChaosMachine);
        this._craftings = goblin.ItemCraftings.Where(c => GoblinUpgradeFailToZeroPlugIn.LevelUpgradeCraftingNumbers.Contains(c.Number)).ToList();
    }

    /// <summary>
    /// All six combinations from +10 to +15 are found.
    /// </summary>
    [Test]
    public void FindsTheSixCombinations()
    {
        Assert.That(this._craftings, Has.Count.EqualTo(6));
    }

    /// <summary>
    /// The upgraded item goes back to +0 when the combination fails.
    /// </summary>
    [Test]
    public void TheItemGoesBackToZero()
    {
        foreach (var crafting in this._craftings)
        {
            var item = crafting.SimpleCraftingSettings!.RequiredItems.Single(r => r.Reference > 0);
            Assert.That(item.FailResult, Is.EqualTo(MixResult.DowngradedToZero), crafting.Name);
        }
    }

    /// <summary>
    /// The jewels are still lost when the combination fails.
    /// </summary>
    [Test]
    public void TheJewelsAreStillLost()
    {
        foreach (var crafting in this._craftings)
        {
            foreach (var jewel in crafting.SimpleCraftingSettings!.RequiredItems.Where(r => r.Reference == 0))
            {
                Assert.That(jewel.FailResult, Is.EqualTo(MixResult.Disappear), crafting.Name);
            }
        }
    }
}
