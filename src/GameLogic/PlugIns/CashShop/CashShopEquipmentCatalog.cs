// <copyright file="CashShopEquipmentCatalog.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.CashShop;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;

/// <summary>
/// The weapons, shields and armor sets which the cash shop of MU Cyber sells per class: every kind of weapon of the
/// class and its sets, from a drop level of about 70 up to the best ones. Items with sockets and the ones of the
/// Archangel aren't sold. The items are +9 with Luck, and the price and the excellent options depend on the drop
/// level of the item (of the armor, for a set).
/// </summary>
public static class CashShopEquipmentCatalog
{
    /// <summary>
    /// The category of the weapons and shields.
    /// </summary>
    public const string WeaponsCategory = "Armas";

    /// <summary>
    /// The category of the armor sets.
    /// </summary>
    public const string SetsCategory = "Sets";

    /// <summary>
    /// The level of the items.
    /// </summary>
    public const byte ItemLevel = 9;

    /// <summary>
    /// The first group of the armor pieces (helms).
    /// </summary>
    public const byte FirstArmorGroup = 7;

    /// <summary>
    /// The last group of the armor pieces (boots).
    /// </summary>
    public const byte LastArmorGroup = 11;

    /// <summary>
    /// The group of the armors, whose number is the number of the set.
    /// </summary>
    public const byte ArmorGroup = 8;

    /// <summary>
    /// The price bands, from the weakest to the strongest: the drop level from which they apply, the price of a
    /// weapon, the price of an armor piece and how many excellent options the buyer chooses.
    /// </summary>
    private static readonly (int MinimumDropLevel, int WeaponPrice, int ArmorPiecePrice, byte ExcellentChoices)[] Bands =
    [
        (0, 200, 150, 1),
        (80, 400, 300, 1),
        (110, 800, 600, 1),
        (140, 2000, 1500, 2),
    ];

    /// <summary>
    /// Gets the prices of the bands, from the weakest to the strongest: of a weapon and of an armor piece.
    /// </summary>
    public static IReadOnlyList<(int WeaponPrice, int ArmorPiecePrice)> Prices { get; } =
        Bands.Select(b => (b.WeaponPrice, b.ArmorPiecePrice)).ToList();

    /// <summary>
    /// Gets the equipment per class: the tab, the weapons and shields (group and number) and the armor sets (number of the armor).
    /// </summary>
    public static IReadOnlyList<ClassEquipment> Classes { get; } =
    [
        new(
            "DK",
            [
                (0, 16), // Sword of Destruction
                (0, 17), // Dark Breaker
                (0, 24), // Daybreak
                (0, 20), // Knight Blade
                (0, 22), // Bone Blade
                (2, 6), // Chaos Dragon Axe
                (3, 10), // Dragon Spear
                (3, 11), // Beuroba
                (6, 13), // Dragon Shield
            ],
            [34, 16, 17, 21, 29]), // Ashcrow, Black Dragon, Dark Phoenix, Great Dragon, Dragon Knight
        new(
            "DW",
            [
                (5, 7), // Chaos Lightning Staff
                (5, 8), // Staff of Destruction
                (5, 13), // Platina Staff
                (5, 11), // Staff of Kundun
                (5, 12), // Grand Viper Staff
                (5, 33), // Chromatic Staff
                (6, 15), // Grand Soul Shield
            ],
            [35, 18, 22, 30]), // Eclipse, Grand Soul, Dark Soul, Venom Mist
        new(
            "Elfa",
            [
                (4, 6), // Chaos Nature Bow
                (4, 17), // Celestial Bow
                (4, 22), // Albatross Bow
                (4, 20), // Arrow Viper Bow
                (4, 24), // Air Lyn Bow
                (4, 21), // Sylph Wind Bow
                (4, 14), // Aquagold Crossbow
                (4, 16), // Saint Crossbow
                (4, 19), // Great Reign Crossbow
                (2, 7), // Elemental Mace
                (6, 16), // Elemental Shield
            ],
            [36, 19, 24, 31]), // Iris, Divine, Red Spirit, Sylphid Ray
        new(
            "MG",
            [
                (0, 16), // Sword of Destruction
                (0, 31), // Rune Blade
                (0, 18), // Thunder Blade
                (0, 25), // Sword Dancer
                (0, 21), // Dark Reign Blade
                (0, 23), // Explosion Blade
                (5, 7), // Chaos Lightning Staff
            ],
            [15, 37, 20, 23, 32]), // Storm Crow, Valiant, Thunder Hawk, Hurricane, Volcano
        new(
            "DL",
            [
                (2, 9), // Master Scepter
                (2, 10), // Great Scepter
                (2, 11), // Lord Scepter
                (2, 15), // Shining Scepter
                (2, 12), // Great Lord Scepter
                (2, 14), // Soleil Scepter
                (2, 18), // Stryker Scepter
                (6, 21), // Cross Shield
            ],
            [26, 27, 38, 28, 33]), // Adamantine, Dark Steel, Glorious, Dark Master, Sunlight
        new(
            "SUM",
            [
                (5, 17), // Ancient Stick
                (5, 18), // Demonic Stick
                (5, 19), // Storm Blitz Stick
                (5, 34), // Raven Stick
                (5, 21), // Book of Sahamutt
                (5, 22), // Book of Neil
                (5, 23), // Book of Lagle
            ],
            [41, 42, 44, 43]), // Ancient, Black Rose, Lilium, Aura
        new(
            "RF",
            [
                (0, 32), // Sacred Glove
                (0, 33), // Storm Hard Glove
                (0, 34), // Piercing Blade Glove
                (0, 35), // Phoenix Soul Star
            ],
            [59, 60, 61, 73]), // Sacred, Storm Hard, Piercing, Phoenix Soul
    ];

    /// <summary>
    /// Gets the price band of an item by its drop level.
    /// </summary>
    /// <param name="dropLevel">The drop level of the item (of the armor, for a set).</param>
    /// <returns>The price of a weapon, the price of an armor piece and how many excellent options the buyer chooses.</returns>
    public static (int WeaponPrice, int ArmorPiecePrice, byte ExcellentChoices) GetBand(int dropLevel)
    {
        var band = Bands.Last(b => dropLevel >= b.MinimumDropLevel);
        return (band.WeaponPrice, band.ArmorPiecePrice, band.ExcellentChoices);
    }

    /// <summary>
    /// Creates the products of the equipment of a class, in the order of the shop: the weapons and shields by
    /// their drop level, then the sets by the drop level of their armor, each from the helm to the boots.
    /// Items which don't exist in the game configuration are left out. The products have no number yet.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration with the items.</param>
    /// <param name="equipment">The equipment of the class.</param>
    /// <returns>The products.</returns>
    public static List<CashShopProductDefinition> CreateProducts(GameConfiguration gameConfiguration, ClassEquipment equipment)
    {
        ItemDefinition? Find(byte group, short number) => gameConfiguration.Items.FirstOrDefault(i => i.Group == group && i.Number == number);

        var products = new List<CashShopProductDefinition>();
        var weapons = equipment.Weapons
            .Select(w => Find(w.Group, w.Number))
            .OfType<ItemDefinition>()
            .Select((item, index) => (Item: item, Index: index))
            .OrderBy(w => w.Item.DropLevel)
            .ThenBy(w => w.Index);
        foreach (var (weapon, _) in weapons)
        {
            var (price, _, choices) = GetBand(weapon.DropLevel);
            products.Add(CreateProduct(equipment.Tab, WeaponsCategory, weapon, price, choices));
        }

        var sets = equipment.Sets
            .Select(number => Find(ArmorGroup, number))
            .OfType<ItemDefinition>()
            .Select((armor, index) => (Armor: armor, Index: index))
            .OrderBy(s => s.Armor.DropLevel)
            .ThenBy(s => s.Index);
        foreach (var (armor, _) in sets)
        {
            var (_, price, choices) = GetBand(armor.DropLevel);
            for (var group = FirstArmorGroup; group <= LastArmorGroup; group++)
            {
                if (Find(group, armor.Number) is { } piece)
                {
                    products.Add(CreateProduct(equipment.Tab, SetsCategory, piece, price, choices));
                }
            }
        }

        return products;
    }

    private static CashShopProductDefinition CreateProduct(string tab, string category, ItemDefinition item, int price, byte excellentChoices)
    {
        return new CashShopProductDefinition
        {
            Tab = tab,
            Category = category,
            Item = item,
            ItemLevel = Math.Min(ItemLevel, item.MaximumItemLevel),
            Skill = item.Skill is not null,
            Luck = true,
            OptionLevel = 1,
            ExcellentOptionChoices = excellentChoices,
            Price = price,
        };
    }

    /// <summary>
    /// The equipment which the cash shop sells to a class.
    /// </summary>
    /// <param name="Tab">The tab of the class in the shop.</param>
    /// <param name="Weapons">The weapons and shields, by group and number.</param>
    /// <param name="Sets">The armor sets, by the number of their armor.</param>
    public sealed record ClassEquipment(string Tab, (byte Group, short Number)[] Weapons, short[] Sets);
}
