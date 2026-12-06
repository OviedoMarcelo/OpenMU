// <copyright file="CompleteCashShopEquipmentTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Tests;

using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.PlugIns.CashShop;
using MUnique.OpenMU.Persistence.Initialization.Updates;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests <see cref="CompleteCashShopEquipmentPlugIn"/> on a season 6 database with the catalog in tiers of the economy for the wipe.
/// </summary>
[TestFixture]
internal class CompleteCashShopEquipmentTest
{
    private const int EditedPrice = 123;

    private GameConfiguration _gameConfiguration = null!;
    private List<JsonObject> _before = null!;
    private List<JsonObject> _products = null!;
    private string? _firstResult;
    private string? _secondResult;

    /// <summary>
    /// Creates a season 6 database with the catalog in tiers, edits a product like in the admin panel and
    /// applies the update twice.
    /// </summary>
    [OneTimeSetUp]
    public async Task SetUpAsync()
    {
        var contextProvider = new InMemoryPersistenceContextProvider();
        var dataInitialization = new VersionSeasonSix.DataInitialization(contextProvider, new NullLoggerFactory());
        await dataInitialization.CreateInitialDataAsync(1, true).ConfigureAwait(false);

        var context = contextProvider.CreateNewContext();
        this._gameConfiguration = (await context.GetAsync<GameConfiguration>().ConfigureAwait(false)).First();
        await new AddIcarusGuardianPlugIn().ApplyUpdateAsync(context, this._gameConfiguration).ConfigureAwait(false);
        await new ApplyEconomyForTheWipePlugIn().ApplyUpdateAsync(context, this._gameConfiguration).ConfigureAwait(false);
        await new StoresForTheRelaunchPlugIn().ApplyUpdateAsync(context, this._gameConfiguration).ConfigureAwait(false);

        // The Bone Blade of the strongest tier of the DK, with a price edited in the admin panel.
        var cashShop = this.CashShop();
        var configuration = JsonNode.Parse(cashShop.CustomConfiguration!)!.AsObject();
        var boneBlade = Products(configuration).Single(p => (string)p["Tab"]! == "DK" && IsItem(p, 0, 22));
        boneBlade["Price"] = EditedPrice;
        cashShop.CustomConfiguration = configuration.ToJsonString();
        this._before = Products(JsonNode.Parse(cashShop.CustomConfiguration)!.AsObject());

        var update = new CompleteCashShopEquipmentPlugIn();
        await update.ApplyUpdateAsync(context, this._gameConfiguration).ConfigureAwait(false);
        this._firstResult = cashShop.CustomConfiguration;
        await update.ApplyUpdateAsync(context, this._gameConfiguration).ConfigureAwait(false);
        this._secondResult = cashShop.CustomConfiguration;
        this._products = Products(JsonNode.Parse(this._secondResult!)!.AsObject());
    }

    /// <summary>
    /// Tests that every class sells all the weapons and set pieces of the catalog, active, +9 with Luck and +4.
    /// </summary>
    [Test]
    public void EveryClassSellsItsEquipment()
    {
        foreach (var equipment in CashShopEquipmentCatalog.Classes)
        {
            var wanted = CashShopEquipmentCatalog.CreateProducts(this._gameConfiguration, equipment);
            Assert.That(wanted, Has.Count.EqualTo(equipment.Weapons.Length + this.CountPieces(equipment)), equipment.Tab);
            var active = this._products.Where(p => (string)p["Tab"]! == equipment.Tab && IsActive(p) && p["Item"] is not null).ToList();
            foreach (var product in wanted)
            {
                var name = $"{equipment.Tab}: {product.Item!.Name}";
                var match = active.Where(p => IsItem(p, product.Item.Group, product.Item.Number)).ToList();
                Assert.That(match, Has.Count.EqualTo(1), name);
                Assert.That((int)match[0]["ItemLevel"]!, Is.EqualTo(9), name);
                Assert.That((bool)match[0]["Luck"]!, Is.True, name);
                Assert.That((int)match[0]["OptionLevel"]!, Is.GreaterThanOrEqualTo(1), name);
            }
        }
    }

    /// <summary>
    /// Tests that every item of the catalog exists, has no sockets and has enough excellent options for the choices,
    /// so that the shop doesn't leave it out.
    /// </summary>
    [Test]
    public void EveryItemOfTheCatalogCanBeSold()
    {
        foreach (var equipment in CashShopEquipmentCatalog.Classes)
        {
            foreach (var product in CashShopEquipmentCatalog.CreateProducts(this._gameConfiguration, equipment))
            {
                var item = product.Item!;
                var excellent = item.PossibleItemOptions.SelectMany(o => o.PossibleOptions)
                    .Where(o => o.OptionType == ItemOptionTypes.Excellent && o.Number is >= 1 and <= 6)
                    .Select(o => o.Number)
                    .Distinct()
                    .Count();
                Assert.That(item.MaximumSockets, Is.Zero, item.Name.ToString());
                Assert.That(excellent, Is.GreaterThanOrEqualTo(product.ExcellentOptionChoices), item.Name.ToString());
            }
        }
    }

    /// <summary>
    /// Tests that new products get the price of their band, and existing ones keep theirs.
    /// </summary>
    [Test]
    public void PricesAreByDropLevelAndEditedPricesStay()
    {
        var dk = this._products.Where(p => (string)p["Tab"]! == "DK").ToList();
        Assert.That((int)dk.Single(p => IsItem(p, 0, 22))["Price"]!, Is.EqualTo(EditedPrice), "Bone Blade, edited");
        Assert.That((int)dk.Single(p => IsItem(p, 0, 17))["Price"]!, Is.EqualTo(400), "Dark Breaker, drop level 104, of the old tiers");
        Assert.That((int)dk.Single(p => IsItem(p, 3, 10))["Price"]!, Is.EqualTo(400), "Dragon Spear, drop level 92");
        Assert.That((int)dk.Single(p => IsItem(p, 2, 6))["Price"]!, Is.EqualTo(200), "Chaos Dragon Axe, drop level 75");
        Assert.That(dk.Where(p => IsItem(p, 0, 20)).Select(p => ((int)p["Price"]!, (int)p["ExcellentOptionChoices"]!)), Is.EqualTo(new[] { (2000, 2) }), "Knight Blade, drop level 140");
        Assert.That(dk.Where(p => IsItem(p, 9, 29)).Select(p => (int)p["Price"]!), Is.EqualTo(new[] { 1500 }), "Dragon Knight Pants, drop level 140");
    }

    /// <summary>
    /// Tests that equipment which isn't in the catalog is deactivated and kept, and other products stay as they are.
    /// </summary>
    [Test]
    public void OtherEquipmentIsDeactivatedAndOtherProductsStay()
    {
        var catalog = CashShopEquipmentCatalog.Classes.ToDictionary(c => c.Tab, c => CashShopEquipmentCatalog.CreateProducts(this._gameConfiguration, c));
        var outdated = this._before.Where(p => p["Item"] is not null
                                               && catalog.TryGetValue((string)p["Tab"]!, out var wanted)
                                               && !wanted.Any(w => IsItem(p, w.Item!.Group, w.Item.Number)))
            .Select(p => (int)p["Number"]!)
            .ToList();
        Assert.That(outdated, Is.Not.Empty);
        foreach (var number in outdated)
        {
            Assert.That(IsActive(this._products.Single(p => (int)p["Number"]! == number)), Is.False, number.ToString());
        }

        var extrasBefore = this._before.Where(p => (string)p["Tab"]! == "Extras").Select(p => p.ToJsonString());
        var extrasAfter = this._products.Where(p => (string)p["Tab"]! == "Extras").Select(p => p.ToJsonString());
        Assert.That(extrasAfter, Is.EqualTo(extrasBefore));
    }

    /// <summary>
    /// Tests that the numbers are unique, that the new ones are in the numbers of their class, and that the old ones stay.
    /// </summary>
    [Test]
    public void NumbersAreUniqueAndPerClass()
    {
        Assert.That(this._products.Select(p => (int)p["Number"]!), Is.Unique);
        var oldNumbers = this._before.Select(p => (int)p["Number"]!).ToHashSet();
        Assert.That(oldNumbers.IsSubsetOf(this._products.Select(p => (int)p["Number"]!)), Is.True);

        var classIndex = 0;
        foreach (var equipment in CashShopEquipmentCatalog.Classes)
        {
            classIndex++;
            var newNumbers = this._products.Where(p => (string)p["Tab"]! == equipment.Tab).Select(p => (int)p["Number"]!).Where(n => !oldNumbers.Contains(n)).ToList();
            Assert.That(newNumbers, Is.Not.Empty, equipment.Tab);
            Assert.That(newNumbers.All(n => n > classIndex * 100 && n < (classIndex + 1) * 100), Is.True, equipment.Tab);
        }
    }

    /// <summary>
    /// Tests that the weapons of a tab come first, by drop level, then the sets, and that the tabs keep their order.
    /// </summary>
    [Test]
    public void EquipmentIsSortedAndTabsKeepTheirOrder()
    {
        var tabsBefore = this._before.Select(p => (string)p["Tab"]!).Distinct();
        Assert.That(this._products.Select(p => (string)p["Tab"]!).Distinct(), Is.EqualTo(tabsBefore));

        var dk = this._products.Where(p => (string)p["Tab"]! == "DK" && IsActive(p)).ToList();
        var categories = dk.Select(p => (string)p["Category"]!).ToList();
        Assert.That(categories.IndexOf("Sets"), Is.EqualTo(categories.LastIndexOf("Armas") + 1));
        Assert.That(dk.Take(3).Select(p => (int)p["Price"]!), Is.EqualTo(new[] { 200, 200, 400 }), "Dragon Shield, Chaos Dragon Axe, Sword of Destruction");
    }

    /// <summary>
    /// Tests that applying the update again changes nothing.
    /// </summary>
    [Test]
    public void SecondUpdateChangesNothing()
    {
        Assert.That(this._secondResult, Is.EqualTo(this._firstResult));
    }

    /// <summary>
    /// Tests that the category of the tab is kept when the tab names it differently, and that an empty shop stays empty.
    /// </summary>
    [Test]
    public void KeepsTheCategoryOfTheTabAndIgnoresAnEmptyShop()
    {
        var helm = "00000080-0007-0010-0000-000000000000"; // Black Dragon Helm
        var json = $$$"""{"$id":"","CurrencyName":"Cyber Coins","Products":{"$id":"","$values":[{"$id":"","Number":101,"Tab":"DK","Category":"Set","Item":{"$ref":"{{{helm}}}"},"Price":800}]}}""";
        var result = JsonNode.Parse(CompleteCashShopEquipmentPlugIn.CompleteEquipment(json, this._gameConfiguration)!)!.AsObject();
        var dk = Products(result).Where(p => (string)p["Tab"]! == "DK").ToList();
        Assert.That(dk.Where(p => IsItem(p, 8, 16)).Select(p => (string)p["Category"]!), Is.EqualTo(new[] { "Set" }), "Black Dragon Armor");
        Assert.That((int)dk.Single(p => IsItem(p, 7, 16))["Price"]!, Is.EqualTo(800), "Black Dragon Helm, existing");
        Assert.That((string)result["CurrencyName"]!, Is.EqualTo("Cyber Coins"));

        Assert.That(CompleteCashShopEquipmentPlugIn.CompleteEquipment(null, this._gameConfiguration), Is.Null);
    }

    private static List<JsonObject> Products(JsonObject configuration)
    {
        var node = configuration["Products"]!;
        return (node as JsonArray ?? node["$values"]!.AsArray()).Select(p => p!.AsObject()).ToList();
    }

    private static bool IsItem(JsonObject product, byte group, short number)
    {
        var id = (product["Item"]?["$ref"] ?? product["Item"]?["$id"])?.ToString();
        return Guid.TryParse(id, out var guid) && guid == new Guid(0x80, group, number, 0, 0, 0, 0, 0, 0, 0, 0);
    }

    private static bool IsActive(JsonObject product) => product["IsActive"]?.GetValue<bool>() ?? true;

    private int CountPieces(CashShopEquipmentCatalog.ClassEquipment equipment) =>
        equipment.Sets.Sum(set => this._gameConfiguration.Items.Count(i => i.Group is >= 7 and <= 11 && i.Number == set));

    private PlugInConfiguration CashShop() =>
        this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(CashShopPlugIn).GUID);
}
