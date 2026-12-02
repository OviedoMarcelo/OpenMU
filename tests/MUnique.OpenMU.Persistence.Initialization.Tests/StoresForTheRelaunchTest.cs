// <copyright file="StoresForTheRelaunchTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Tests;

using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.Persistence.Initialization.Updates;
using MUnique.OpenMU.Persistence.InMemory;

/// <summary>
/// Tests the update of the stores for the relaunch.
/// </summary>
[TestFixture]
internal class StoresForTheRelaunchTest
{
    private GameConfiguration _gameConfiguration = null!;
    private List<MonsterDefinition> _merchants = null!;
    private HashSet<MonsterDefinition> _potionMerchants = null!;
    private Dictionary<Item, byte> _ammunitionLevels = null!;

    /// <summary>
    /// Creates a season 6 database, removes the options of the sets of Elf Lala (like the Wind and Spirit sets on the
    /// server), and applies the update twice, like an admin who installs it again.
    /// </summary>
    [OneTimeSetUp]
    public async Task SetUpAsync()
    {
        var contextProvider = new InMemoryPersistenceContextProvider();
        var dataInitialization = new VersionSeasonSix.DataInitialization(contextProvider, new NullLoggerFactory());
        await dataInitialization.CreateInitialDataAsync(1, true).ConfigureAwait(false);

        var context = contextProvider.CreateNewContext();
        this._gameConfiguration = (await context.GetAsync<GameConfiguration>().ConfigureAwait(false)).First();
        this._merchants = this._gameConfiguration.Monsters.Where(m => m.MerchantStore is not null).ToList();
        this._potionMerchants = this._merchants.Where(m => m.MerchantStore!.Items.Any(i => StoresForTheRelaunchPlugIn.IsPotion(i.Definition))).ToHashSet();
        this._ammunitionLevels = this._merchants.SelectMany(m => m.MerchantStore!.Items)
            .Where(i => i.Definition?.IsAmmunition is true)
            .ToDictionary(i => i, i => i.Level);

        var elfLala = this._merchants.First(m => m.Number == AddElfSetsToElfLalaPlugIn.ElfLalaNumber).MerchantStore!;
        foreach (var item in elfLala.Items.Where(i => StoresForTheRelaunchPlugIn.IsEquipment(i.Definition)))
        {
            item.ItemOptions.Clear();
        }

        var update = new StoresForTheRelaunchPlugIn();
        await update.ApplyUpdateAsync(context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(context, this._gameConfiguration).ConfigureAwait(false);
    }

    /// <summary>
    /// Every weapon, shield and set piece of every store is at least +3, with Luck and the option +4, once,
    /// and its durability fits its level.
    /// </summary>
    [Test]
    public void EveryEquipmentIsAtLeastPlus3WithLuckAndOption()
    {
        var items = this._merchants.SelectMany(m => m.MerchantStore!.Items).Where(i => StoresForTheRelaunchPlugIn.IsEquipment(i.Definition)).ToList();
        Assert.That(items, Is.Not.Empty);
        foreach (var item in items)
        {
            var name = $"{item.Definition} +{item.Level}";
            Assert.That(item.Level, Is.GreaterThanOrEqualTo(StoresForTheRelaunchPlugIn.MinimumEquipmentLevel), name);
            Assert.That(item.Durability, Is.EqualTo(item.GetMaximumDurabilityOfOnePiece()), name);
            foreach (var optionType in new[] { ItemOptionTypes.Luck, ItemOptionTypes.Option })
            {
                var isPossible = item.Definition!.PossibleItemOptions.SelectMany(o => o.PossibleOptions).Any(o => o.OptionType == optionType);
                var options = item.ItemOptions.Where(o => o.ItemOption!.OptionType == optionType).ToList();
                Assert.That(options, Has.Count.EqualTo(isPossible ? 1 : 0), $"{name}: {optionType.Name}");
                if (optionType == ItemOptionTypes.Option && isPossible)
                {
                    Assert.That(options[0].Level, Is.GreaterThanOrEqualTo(1), name);
                }
            }
        }
    }

    /// <summary>
    /// Arrows and bolts don't change.
    /// </summary>
    [Test]
    public void AmmunitionStaysTheSame()
    {
        Assert.That(this._ammunitionLevels, Is.Not.Empty);
        foreach (var (item, level) in this._ammunitionLevels)
        {
            Assert.That(item.Level, Is.EqualTo(level), item.Definition!.ToString());
            Assert.That(item.ItemOptions, Is.Empty, item.Definition!.ToString());
        }
    }

    /// <summary>
    /// Every store which sold potions sells the same ones, in the same places, for the same prices.
    /// </summary>
    [Test]
    public void PotionStoresSellTheSamePotions()
    {
        Assert.That(this._potionMerchants, Has.Count.GreaterThan(1));
        var expected = StoresForTheRelaunchPlugIn.Potions
            .Select((p, index) => $"{index}: {p.Number} x{p.Quantity} {p.PricePerPiece}")
            .ToList();
        foreach (var merchant in this._potionMerchants)
        {
            var potions = merchant.MerchantStore!.Items
                .Where(i => StoresForTheRelaunchPlugIn.IsPotion(i.Definition))
                .OrderBy(i => i.ItemSlot)
                .Select(i => $"{i.ItemSlot}: {i.Definition!.Number} x{(int)i.Durability} {i.StorePrice}")
                .ToList();
            Assert.That(potions, Is.EqualTo(expected), merchant.Designation);
            Assert.That(merchant.MerchantStore.Items.Where(i => StoresForTheRelaunchPlugIn.IsPotion(i.Definition)).All(i => i.Level == 0), merchant.Designation);
        }
    }

    /// <summary>
    /// Every item of every store is inside the grid of the store, and no item lies on another one.
    /// </summary>
    [Test]
    public void ItemsDoNotOverlap()
    {
        foreach (var merchant in this._merchants)
        {
            var occupiedBy = new Item?[StoresForTheRelaunchPlugIn.StoreColumns * StoresForTheRelaunchPlugIn.StoreRows];
            foreach (var item in merchant.MerchantStore!.Items)
            {
                var definition = item.Definition!;
                var (row, column) = (item.ItemSlot / StoresForTheRelaunchPlugIn.StoreColumns, item.ItemSlot % StoresForTheRelaunchPlugIn.StoreColumns);
                Assert.That(row + definition.Height, Is.LessThanOrEqualTo(StoresForTheRelaunchPlugIn.StoreRows), $"{merchant.Designation}: {definition}");
                Assert.That(column + definition.Width, Is.LessThanOrEqualTo(StoresForTheRelaunchPlugIn.StoreColumns), $"{merchant.Designation}: {definition}");
                for (var r = row; r < row + definition.Height; r++)
                {
                    for (var c = column; c < column + definition.Width; c++)
                    {
                        var index = (r * StoresForTheRelaunchPlugIn.StoreColumns) + c;
                        Assert.That(occupiedBy[index], Is.Null, $"{merchant.Designation}: {definition} lies on {occupiedBy[index]?.Definition}");
                        occupiedBy[index] = item;
                    }
                }
            }
        }
    }

    /// <summary>
    /// The added items are in their stores, once, also after applying the update twice.
    /// </summary>
    [Test]
    public void AdditionsAreSoldOnce()
    {
        var checkedAdditions = 0;
        foreach (var addition in StoresForTheRelaunchPlugIn.Additions)
        {
            var merchant = this._merchants.FirstOrDefault(m => m.Number == addition.MerchantNumber);
            var definition = this._gameConfiguration.Items.FirstOrDefault(i => i.Group == addition.Group && i.Number == addition.Number);
            if (merchant is null || definition is null)
            {
                continue;
            }

            Assert.That(merchant.MerchantStore!.Items.Count(i => i.Definition == definition), Is.EqualTo(1), $"{merchant.Designation}: {definition}");
            checkedAdditions++;
        }

        Assert.That(checkedAdditions, Is.GreaterThan(StoresForTheRelaunchPlugIn.Additions.Count / 2));
    }

    /// <summary>
    /// The weapons, shields and set pieces of the cash shop get Luck and +4, found by the reference to their item;
    /// jewels and skins don't change.
    /// </summary>
    [Test]
    public void CashShopEquipmentGetsLuckAndOption()
    {
        const string json = """
            {
              "CurrencyName": "Cyber Coins",
              "Products": { "$id": "1", "$values": [
                { "Number": 1, "Category": "Set", "Type": 0, "Item": { "$ref": "00000080-0007-001d-0000-000000000000" }, "Luck": false, "OptionLevel": 0 },
                { "Number": 2, "Category": "Armas", "Type": 0, "Item": { "$ref": "00000080-0000-0016-0000-000000000000" }, "Luck": true, "OptionLevel": 0 },
                { "Number": 3, "Category": "Skins", "Type": 1, "Item": { "$ref": "00000080-0008-0001-0000-000000000000" }, "Luck": false, "OptionLevel": 0 },
                { "Number": 4, "Category": "Joyas", "Type": 0, "Item": { "$ref": "00000080-000e-000d-0000-000000000000" }, "Luck": false, "OptionLevel": 0 },
                { "Number": 5, "Category": "Set", "Type": 0, "Item": { "$ref": "00000080-0009-001d-0000-000000000000" }, "Luck": true, "OptionLevel": 3 }
              ] }
            }
            """;

        var result = JsonNode.Parse(StoresForTheRelaunchPlugIn.UpgradeCashShopEquipment(json, (group, _) => group <= 11)!)!;
        var products = result["Products"]!["$values"]!.AsArray();

        Assert.That(result["CurrencyName"]!.GetValue<string>(), Is.EqualTo("Cyber Coins"));
        Assert.That(products[0]!["Luck"]!.GetValue<bool>(), Is.True, "set");
        Assert.That(products[0]!["OptionLevel"]!.GetValue<int>(), Is.EqualTo(1), "set");
        Assert.That(products[1]!["OptionLevel"]!.GetValue<int>(), Is.EqualTo(1), "weapon");
        Assert.That(products[2]!["Luck"]!.GetValue<bool>(), Is.False, "skin");
        Assert.That(products[3]!["Luck"]!.GetValue<bool>(), Is.False, "jewel");
        Assert.That(products[4]!["OptionLevel"]!.GetValue<int>(), Is.EqualTo(3), "a higher option stays");
    }

    /// <summary>
    /// Without changes, the configuration is returned as it is.
    /// </summary>
    [Test]
    public void CashShopWithoutEquipmentStaysTheSame()
    {
        const string json = """{ "Products": [ { "Number": 4, "Category": "Joyas", "Type": 0, "Item": { "$ref": "00000080-000e-000d-0000-000000000000" } } ] }""";
        Assert.That(StoresForTheRelaunchPlugIn.UpgradeCashShopEquipment(json, (group, _) => group <= 11), Is.SameAs(json));
    }
}
