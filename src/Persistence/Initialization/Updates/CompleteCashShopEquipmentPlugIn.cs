// <copyright file="CompleteCashShopEquipmentPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.PlugIns.CashShop;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Completes the weapons, shields and armor sets of the cash shop with <see cref="CashShopEquipmentCatalog"/>:
/// every class gets every kind of its weapons and its sets, from a drop level of about 70 up to the best ones.
/// <list type="bullet">
///   <item>Products which the shop sells already stay as they are (price and options edited in the admin panel too).</item>
///   <item>The missing ones are added, with the price of their band of drop level and a free number of the class (e.g. 101 to 199 for the DK).</item>
///   <item>Weapons and set pieces of the class tabs which aren't in the catalog anymore are deactivated, not deleted.</item>
///   <item>The equipment of each tab is sorted: weapons by drop level, then the sets. The other products keep their place.</item>
/// </list>
/// </summary>
[PlugIn]
[Display(Name = PlugInName, Description = PlugInDescription)]
[Guid("E1C84564-B9EB-48DE-9C91-5268CAB4AE48")]
public class CompleteCashShopEquipmentPlugIn : UpdatePlugInBase
{
    /// <summary>
    /// The plug-in name.
    /// </summary>
    public const string PlugInName = "Complete the equipment of the cash shop";

    /// <summary>
    /// The plug-in description.
    /// </summary>
    public const string PlugInDescription = "Every class gets all its weapons and sets in the cash shop, from drop level ~70 up to the best ones, "
                                            + "without sockets: +9, Luck, +4 and excellent options to choose, priced by drop level. "
                                            + "Products which exist stay as they are; equipment which isn't in the catalog anymore is deactivated.";

    /// <summary>
    /// The number of product numbers of a class: the DK has 101 to 199, the DW 201 to 299 and so on.
    /// </summary>
    public const int NumbersPerClass = 100;

    /// <summary>
    /// The first number for the products of a class which don't fit into the numbers of the class.
    /// </summary>
    public const int OverflowNumber = 5001;

    /// <summary>
    /// The highest number of a product which the shop shows.
    /// </summary>
    public const int MaximumNumber = 9999;

    private static readonly JsonSerializerOptions IndentedJson = new() { WriteIndented = true };

    /// <inheritdoc />
    public override string Name => PlugInName;

    /// <inheritdoc />
    public override string Description => PlugInDescription;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => false;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Completes the equipment of a serialized cash shop configuration.
    /// </summary>
    /// <param name="json">The serialized <see cref="CashShopConfiguration"/>.</param>
    /// <param name="gameConfiguration">The game configuration with the items.</param>
    /// <returns>The changed configuration; the same, if there is nothing to change.</returns>
    public static string? CompleteEquipment(string? json, GameConfiguration gameConfiguration)
    {
        if (string.IsNullOrWhiteSpace(json) || JsonNode.Parse(json) is not JsonObject configuration)
        {
            return json;
        }

        // With preserved references, a list is an object with its elements in "$values".
        var productsNode = configuration[nameof(CashShopConfiguration.Products)];
        if ((productsNode as JsonArray ?? (productsNode as JsonObject)?["$values"] as JsonArray) is not { } list)
        {
            return json;
        }

        var products = list.OfType<JsonObject>().ToList();
        var usedNumbers = products.Select(GetNumber).ToHashSet();
        var blocks = new Dictionary<string, List<JsonObject>>(StringComparer.OrdinalIgnoreCase);
        var classIndex = 0;
        foreach (var equipment in CashShopEquipmentCatalog.Classes)
        {
            classIndex++;
            var existing = products.Where(p => IsEquipmentOfTab(p, equipment.Tab)).ToList();
            var wanted = CashShopEquipmentCatalog.CreateProducts(gameConfiguration, equipment);
            var newNodes = Serialize(wanted);
            var block = new List<JsonObject>();
            for (var i = 0; i < wanted.Count; i++)
            {
                var item = (wanted[i].Item!.Group, wanted[i].Item!.Number);
                var match = existing.FirstOrDefault(p => !block.Contains(p) && StoresForTheRelaunchPlugIn.GetGroupAndNumber(p[nameof(CashShopProductDefinition.Item)]) == item);
                if (match is null)
                {
                    match = newNodes[i];
                    match[nameof(CashShopProductDefinition.Number)] = NextFreeNumber(usedNumbers, classIndex);
                    match[nameof(CashShopProductDefinition.Category)] = CategoryOfTab(existing, wanted[i].Category);
                }
                else if (HasGeneratedPrice(match, wanted[i].Category))
                {
                    // The price of the old tiers, which went by rank and not by drop level: it gets the price of its band.
                    match[nameof(CashShopProductDefinition.Price)] = wanted[i].Price;
                    match[nameof(CashShopProductDefinition.ExcellentOptionChoices)] = wanted[i].ExcellentOptionChoices;
                }

                block.Add(match);
            }

            foreach (var outdated in existing.Where(p => !block.Contains(p)))
            {
                outdated[nameof(CashShopProductDefinition.IsActive)] = false;
                block.Add(outdated);
            }

            blocks[equipment.Tab] = block;
        }

        var result = new List<JsonObject>();
        foreach (var product in products)
        {
            if (CashShopEquipmentCatalog.Classes.FirstOrDefault(c => IsEquipmentOfTab(product, c.Tab)) is not { } equipment)
            {
                result.Add(product);
            }
            else if (blocks.Remove(equipment.Tab, out var block))
            {
                // The equipment of the tab goes to the place of its first product.
                result.AddRange(block);
            }
        }

        // Tabs which had no equipment yet.
        result.AddRange(blocks.Values.SelectMany(b => b));

        var newJson = Rebuild(configuration, list, result);
        return JsonNode.DeepEquals(JsonNode.Parse(json), JsonNode.Parse(newJson)) ? json : newJson;
    }

    /// <inheritdoc />
    protected override ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        var cashShop = gameConfiguration.PlugInConfigurations.FirstOrDefault(c => c.TypeId == typeof(CashShopPlugIn).GUID);
        if (cashShop is not null)
        {
            cashShop.CustomConfiguration = CompleteEquipment(cashShop.CustomConfiguration, gameConfiguration);
        }

        return ValueTask.CompletedTask;
    }

    private static string Rebuild(JsonObject configuration, JsonArray list, List<JsonObject> products)
    {
        foreach (var product in products)
        {
            product.Parent?.AsArray().Remove(product);
        }

        list.Clear();
        foreach (var product in products)
        {
            list.Add(product);
        }

        return configuration.ToJsonString(IndentedJson);
    }

    private static List<JsonObject> Serialize(List<CashShopProductDefinition> products)
    {
        var plugInConfiguration = new PlugInConfiguration();
        plugInConfiguration.SetConfiguration(new CashShopConfiguration { Products = products }, new ExistingObjectsReferenceHandler());
        var node = JsonNode.Parse(plugInConfiguration.CustomConfiguration!)![nameof(CashShopConfiguration.Products)];
        var list = node as JsonArray ?? node!["$values"]!.AsArray();
        return list.Select(p => p!.DeepClone().AsObject()).ToList();
    }

    private static bool IsEquipmentOfTab(JsonObject product, string tab)
    {
        return string.Equals(product[nameof(CashShopProductDefinition.Tab)]?.ToString()?.Trim(), tab, StringComparison.OrdinalIgnoreCase)
               && StoresForTheRelaunchPlugIn.IsItemProduct(product[nameof(CashShopProductDefinition.Type)])
               && StoresForTheRelaunchPlugIn.GetGroupAndNumber(product[nameof(CashShopProductDefinition.Item)]) is { Group: <= CashShopEquipmentCatalog.LastArmorGroup };
    }

    /// <summary>
    /// Gets the name of the category which the tab uses already, e.g. "Set" instead of "Sets".
    /// </summary>
    private static string CategoryOfTab(List<JsonObject> existing, string category)
    {
        var isSets = category == CashShopEquipmentCatalog.SetsCategory;
        var names = existing.Select(p => p[nameof(CashShopProductDefinition.Category)]?.ToString()?.Trim()).OfType<string>();
        return names.FirstOrDefault(n => isSets
            ? n.StartsWith("Set", StringComparison.OrdinalIgnoreCase)
            : string.Equals(n, category, StringComparison.OrdinalIgnoreCase)) ?? category;
    }

    /// <summary>
    /// Determines whether the product has a price which a catalog created (of the old tiers or of a band), and not one
    /// which was edited in the admin panel. The old tiers had the same prices as the bands.
    /// </summary>
    private static bool HasGeneratedPrice(JsonObject product, string category)
    {
        var price = product[nameof(CashShopProductDefinition.Price)] is JsonValue value && value.TryGetValue<int>(out var number) ? number : -1;
        var isWeapon = category == CashShopEquipmentCatalog.WeaponsCategory;
        return CashShopEquipmentCatalog.Prices.Any(p => (isWeapon ? p.WeaponPrice : p.ArmorPiecePrice) == price);
    }

    private static int GetNumber(JsonObject product)
    {
        return product[nameof(CashShopProductDefinition.Number)] is JsonValue value && value.TryGetValue<int>(out var number) ? number : 0;
    }

    private static int NextFreeNumber(HashSet<int> usedNumbers, int classIndex)
    {
        var number = Enumerable.Range((classIndex * NumbersPerClass) + 1, NumbersPerClass - 1)
            .Concat(Enumerable.Range(OverflowNumber, MaximumNumber - OverflowNumber + 1))
            .First(n => !usedNumbers.Contains(n));
        usedNumbers.Add(number);
        return number;
    }
}
