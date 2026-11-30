// <copyright file="AddElfSetsToElfLalaTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.Persistence.Initialization.Updates;
using MUnique.OpenMU.Persistence.InMemory;

/// <summary>
/// Tests the update which adds the Wind and Spirit sets to Elf Lala.
/// </summary>
[TestFixture]
internal class AddElfSetsToElfLalaTest
{
    private ItemStorage _store = null!;

    /// <summary>
    /// Creates a season 6 database with the store of Elf Lala like on the server (Vine and Silk only),
    /// and applies the update twice, like an admin who installs it again.
    /// </summary>
    [OneTimeSetUp]
    public async Task SetUpAsync()
    {
        var contextProvider = new InMemoryPersistenceContextProvider();
        var dataInitialization = new VersionSeasonSix.DataInitialization(contextProvider, new NullLoggerFactory());
        await dataInitialization.CreateInitialDataAsync(1, true).ConfigureAwait(false);

        var context = contextProvider.CreateNewContext();
        var gameConfiguration = (await context.GetAsync<GameConfiguration>().ConfigureAwait(false)).First();
        this._store = gameConfiguration.Monsters.First(m => m.Number == AddElfSetsToElfLalaPlugIn.ElfLalaNumber).MerchantStore!;

        // Like on the server: some potions and orbs, and the Vine and Silk sets, but no Wind set.
        foreach (var item in this._store.Items.Where(i => i.ItemSlot >= 10 && !(i.Definition!.Group is >= 7 and <= 11 && i.Definition.Number is 10 or 11)).ToList())
        {
            this._store.Items.Remove(item);
        }

        var update = new AddElfSetsToElfLalaPlugIn();
        await update.ApplyUpdateAsync(context, gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(context, gameConfiguration).ConfigureAwait(false);
    }

    /// <summary>
    /// Each piece of the Wind and Spirit sets is sold once.
    /// </summary>
    [Test]
    public void SellsEachPieceOnce()
    {
        foreach (var setNumber in AddElfSetsToElfLalaPlugIn.SetNumbers)
        {
            foreach (var group in AddElfSetsToElfLalaPlugIn.SetGroups)
            {
                Assert.That(this._store.Items.Count(i => i.Definition!.Group == group && i.Definition.Number == setNumber), Is.EqualTo(1), $"set {setNumber}, group {group}");
            }
        }
    }

    /// <summary>
    /// No item of the store overlaps another one, and all fit in the store.
    /// </summary>
    [Test]
    public void ItemsDontOverlap()
    {
        var occupied = new HashSet<int>();
        foreach (var item in this._store.Items)
        {
            var (row, column) = (item.ItemSlot / AddElfSetsToElfLalaPlugIn.StoreColumns, item.ItemSlot % AddElfSetsToElfLalaPlugIn.StoreColumns);
            Assert.That(column + item.Definition!.Width, Is.LessThanOrEqualTo(AddElfSetsToElfLalaPlugIn.StoreColumns), item.Definition.ToString());
            Assert.That(row + item.Definition.Height, Is.LessThanOrEqualTo(AddElfSetsToElfLalaPlugIn.StoreRows), item.Definition.ToString());
            for (var r = row; r < row + item.Definition.Height; r++)
            {
                for (var c = column; c < column + item.Definition.Width; c++)
                {
                    Assert.That(occupied.Add((r * AddElfSetsToElfLalaPlugIn.StoreColumns) + c), Is.True, $"{item.Definition} overlaps at row {r}, column {c}");
                }
            }
        }
    }
}
