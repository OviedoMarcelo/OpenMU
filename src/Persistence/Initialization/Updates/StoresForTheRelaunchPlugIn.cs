// <copyright file="StoresForTheRelaunchPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlugIns.CashShop;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// The NPC stores for the relaunch of the server:
/// <list type="bullet">
///   <item>Every weapon, shield and set piece which is sold, by an NPC or in the cash shop, is at least +3, with Luck and the additional option +4.</item>
///   <item>Every NPC which sells potions sells the same ones, in packs of 1, 10, 50 and 255, for the same prices.</item>
///   <item>Every character class can buy its skills, and the Rage Fighter, Dark Lord and Summoner get the weapons and sets which were missing.</item>
/// </list>
/// The stores which get new items are arranged again, so that every item has its own place in the grid of the store.
/// </summary>
[PlugIn]
[Display(Name = PlugInName, Description = PlugInDescription)]
[Guid("5234CE02-F071-4C21-8F26-D81D0F8F8DB0")]
public class StoresForTheRelaunchPlugIn : UpdatePlugInBase
{
    /// <summary>
    /// The plug-in name.
    /// </summary>
    public const string PlugInName = "Stores for the relaunch";

    /// <summary>
    /// The plug-in description.
    /// </summary>
    public const string PlugInDescription = "Weapons, shields and set pieces of the stores and the cash shop get at least +3, Luck and +4. "
                                            + "Every potion store sells the same potions (1, 10, 50 and 255 pieces) for the same prices. "
                                            + "Every class can buy its skills; the Rage Fighter, Dark Lord and Summoner get the weapons and sets which were missing.";

    /// <summary>
    /// The minimum item level of the weapons, shields and set pieces which are sold.
    /// </summary>
    public const byte MinimumEquipmentLevel = 3;

    /// <summary>
    /// The number of columns of a store.
    /// </summary>
    public const int StoreColumns = AddElfSetsToElfLalaPlugIn.StoreColumns;

    /// <summary>
    /// The number of rows of a store.
    /// </summary>
    public const int StoreRows = AddElfSetsToElfLalaPlugIn.StoreRows;

    /// <summary>
    /// The group of the potions.
    /// </summary>
    public const byte PotionGroup = 14;

    private static readonly JsonSerializerOptions IndentedJson = new() { WriteIndented = true };

    /// <summary>
    /// Gets the potions of every potion store, in the order of their slots.
    /// </summary>
    public static IReadOnlyList<PotionOffer> Potions { get; } = CreatePotions();

    /// <summary>
    /// Gets the items which are added to the stores.
    /// </summary>
    public static IReadOnlyList<StoreAddition> Additions { get; } = CreateAdditions();

    /// <inheritdoc />
    public override string Name => PlugInName;

    /// <inheritdoc />
    public override string Description => PlugInDescription;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => false;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Determines whether the item is a weapon, a shield or a set piece; ammunition isn't.
    /// </summary>
    /// <param name="definition">The definition of the item.</param>
    /// <returns><c>true</c>, if the item is a weapon, a shield or a set piece.</returns>
    public static bool IsEquipment(ItemDefinition? definition) => definition is { Group: <= 11, IsAmmunition: false };

    /// <summary>
    /// Determines whether the item is one of the potions which every potion store sells, of any level.
    /// The stores which sell one of them are the potion stores.
    /// </summary>
    /// <param name="definition">The definition of the item.</param>
    /// <returns><c>true</c>, if the item is one of these potions.</returns>
    public static bool IsPotion(ItemDefinition? definition) => definition is { Group: PotionGroup, Number: (>= 0 and <= 6) or 8 or (>= 35 and <= 40) };

    /// <summary>
    /// Gives the item at least the level +3, Luck and the additional option +4, if it can have them.
    /// Higher levels and options stay.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="item">The item.</param>
    /// <returns><c>true</c>, if the item changed.</returns>
    public static bool UpgradeEquipment(IContext context, Item item)
    {
        var changed = false;
        if (item.Level < MinimumEquipmentLevel)
        {
            item.Level = MinimumEquipmentLevel;
            changed = true;
        }

        changed |= AddOption(context, item, ItemOptionTypes.Luck, 0);
        changed |= AddOption(context, item, ItemOptionTypes.Option, 1);
        if (item.Durability != item.GetMaximumDurabilityOfOnePiece())
        {
            item.Durability = item.GetMaximumDurabilityOfOnePiece();
            changed = true;
        }

        return changed;
    }

    /// <summary>
    /// Gives Luck and at least the additional option +4 to the weapons, shields and set pieces of a serialized
    /// cash shop configuration. The products reference their items, so the configuration isn't deserialized here.
    /// </summary>
    /// <param name="json">The serialized <see cref="CashShopConfiguration"/>.</param>
    /// <param name="isEquipment">Determines, by group and number, whether an item is a weapon, shield or set piece.</param>
    /// <returns>The changed configuration; the same, if there is nothing to change.</returns>
    public static string? UpgradeCashShopEquipment(string? json, Func<byte, short, bool> isEquipment)
    {
        if (string.IsNullOrWhiteSpace(json) || JsonNode.Parse(json) is not JsonObject configuration)
        {
            return json;
        }

        // With preserved references, a list is an object with its elements in "$values".
        var products = configuration[nameof(CashShopConfiguration.Products)];
        if ((products as JsonArray ?? (products as JsonObject)?["$values"] as JsonArray) is not { } list)
        {
            return json;
        }

        var changed = false;
        foreach (var product in list.OfType<JsonObject>())
        {
            if (!IsItemProduct(product[nameof(CashShopProductDefinition.Type)])
                || GetGroupAndNumber(product[nameof(CashShopProductDefinition.Item)]) is not { } item
                || !isEquipment(item.Group, item.Number))
            {
                continue;
            }

            if (product[nameof(CashShopProductDefinition.Luck)]?.GetValue<bool>() != true)
            {
                product[nameof(CashShopProductDefinition.Luck)] = true;
                changed = true;
            }

            if ((product[nameof(CashShopProductDefinition.OptionLevel)]?.GetValue<int>() ?? 0) < 1)
            {
                product[nameof(CashShopProductDefinition.OptionLevel)] = 1;
                changed = true;
            }
        }

        return changed ? configuration.ToJsonString(IndentedJson) : json;
    }

    /// <summary>
    /// Determines whether a product of the cash shop, by its serialized type, gives an item (and not a skin or VIP).
    /// </summary>
    /// <param name="type">The serialized <see cref="CashShopProductDefinition.Type"/>.</param>
    /// <returns><c>true</c>, if the product gives an item.</returns>
    internal static bool IsItemProduct(JsonNode? type)
    {
        if (type is null)
        {
            return true;
        }

        var text = type.ToString();
        return text == "0" || string.Equals(text, nameof(CashShopProductType.Item), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Gets the group and number of the item of a product. A reference to an item definition is its id, which
    /// contains them (see <c>GuidHelper</c>): 00000080-GGGG-NNNN-0000-000000000000.
    /// </summary>
    /// <param name="item">The serialized item definition of the product.</param>
    /// <returns>The group and number; <c>null</c>, if they can't be read.</returns>
    internal static (byte Group, short Number)? GetGroupAndNumber(JsonNode? item)
    {
        if (item is not JsonObject definition)
        {
            return null;
        }

        if (definition[nameof(ItemDefinition.Group)] is JsonValue group && definition[nameof(ItemDefinition.Number)] is JsonValue number)
        {
            return ((byte)group.GetValue<int>(), (short)number.GetValue<int>());
        }

        const int itemDefinitionTypeId = 0x80;
        if (Guid.TryParse((definition["$ref"] ?? definition["$id"])?.ToString(), out var id)
            && id.ToByteArray() is var bytes
            && BitConverter.ToInt32(bytes, 0) == itemDefinitionTypeId)
        {
            return ((byte)BitConverter.ToInt16(bytes, 4), BitConverter.ToInt16(bytes, 6));
        }

        return null;
    }

    /// <inheritdoc />
    protected override async ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        foreach (var merchant in gameConfiguration.Monsters.Where(m => m.MerchantStore is not null))
        {
            await UpdateStoreAsync(context, gameConfiguration, merchant).ConfigureAwait(false);
        }

        var cashShop = gameConfiguration.PlugInConfigurations.FirstOrDefault(c => c.TypeId == typeof(CashShopPlugIn).GUID);
        if (cashShop is not null)
        {
            cashShop.CustomConfiguration = UpgradeCashShopEquipment(
                cashShop.CustomConfiguration,
                (group, number) => IsEquipment(gameConfiguration.Items.FirstOrDefault(i => i.Group == group && i.Number == number)));
        }
    }

    private static async ValueTask UpdateStoreAsync(IContext context, GameConfiguration gameConfiguration, MonsterDefinition merchant)
    {
        var store = merchant.MerchantStore!;
        foreach (var item in store.Items.Where(i => IsEquipment(i.Definition)))
        {
            UpgradeEquipment(context, item);
        }

        var potions = new List<Item>();
        if (store.Items.Any(i => IsPotion(i.Definition)))
        {
            potions = await ReplacePotionsAsync(context, gameConfiguration, store).ConfigureAwait(false);
        }

        var added = new List<Item>();
        foreach (var addition in Additions.Where(a => a.MerchantNumber == merchant.Number))
        {
            var definition = gameConfiguration.Items.FirstOrDefault(i => i.Group == addition.Group && i.Number == addition.Number);
            if (definition is null || store.Items.Any(i => i.Definition == definition))
            {
                continue;
            }

            var item = context.CreateNew<Item>();
            item.Definition = definition;
            item.ItemSlot = byte.MaxValue;
            item.Durability = item.GetMaximumDurabilityOfOnePiece();
            if (IsEquipment(definition))
            {
                UpgradeEquipment(context, item);
            }

            store.Items.Add(item);
            added.Add(item);
        }

        if (potions.Count > 0 || added.Count > 0 || HasMisplacedItems(store))
        {
            Arrange(merchant, store, potions, added);
        }
    }

    /// <summary>
    /// Determines whether an item of the store lies on another one, or outside of the grid.
    /// </summary>
    private static bool HasMisplacedItems(ItemStorage store)
    {
        var grid = new StoreGrid();
        foreach (var item in store.Items.Where(i => i.Definition is not null))
        {
            if (!grid.IsFreeAt(item.ItemSlot, item.Definition!))
            {
                return true;
            }

            grid.Mark(item.ItemSlot, item.Definition!);
        }

        return false;
    }

    /// <summary>
    /// Replaces the potions of the store by the ones of <see cref="Potions"/>, if they are different.
    /// </summary>
    /// <returns>The potions of the store, in the order of their slots; empty, if they didn't change.</returns>
    private static async ValueTask<List<Item>> ReplacePotionsAsync(IContext context, GameConfiguration gameConfiguration, ItemStorage store)
    {
        var current = store.Items.Where(i => IsPotion(i.Definition)).ToList();
        var isAlreadyDone = current.Count == Potions.Count
            && Potions.Select((p, index) => (p, index)).All(t => current.Any(i =>
                i.ItemSlot == t.index && i.Definition!.Number == t.p.Number && i.Level == 0
                && (int)i.Durability == t.p.Quantity && i.StorePrice == t.p.PricePerPiece));
        if (isAlreadyDone)
        {
            return [];
        }

        foreach (var item in current)
        {
            store.Items.Remove(item);
            await context.DeleteAsync(item).ConfigureAwait(false);
        }

        var potions = new List<Item>();
        foreach (var offer in Potions)
        {
            var definition = gameConfiguration.Items.FirstOrDefault(i => i.Group == PotionGroup && i.Number == offer.Number);
            if (definition is null)
            {
                continue;
            }

            var item = context.CreateNew<Item>();
            item.Definition = definition;
            item.Durability = offer.Quantity;
            item.StorePrice = offer.PricePerPiece;
            item.ItemSlot = byte.MaxValue;
            store.Items.Add(item);
            potions.Add(item);
        }

        return potions;
    }

    /// <summary>
    /// Arranges every item of the store again: first the potions, in their order, then the other items which
    /// aren't weapons, shields or set pieces, then those. Inside these blocks, the items keep their previous order,
    /// and the added items come last. If the equipment doesn't fit in this order, the higher items go first.
    /// </summary>
    private static void Arrange(MonsterDefinition merchant, ItemStorage store, IReadOnlyList<Item> potions, IReadOnlyList<Item> added)
    {
        var addedOrder = added.Select((item, index) => (item, index)).ToDictionary(t => t.item, t => t.index);
        int Order(Item item) => addedOrder.TryGetValue(item, out var index) ? byte.MaxValue + 1 + index : item.ItemSlot;

        var others = store.Items.Except(potions).Where(i => i.Definition is not null).ToList();
        var nonEquipment = others.Where(i => !IsEquipment(i.Definition)).OrderBy(Order).ToList();
        var equipment = others.Where(i => IsEquipment(i.Definition)).OrderBy(Order).ToList();

        var slots = TryArrange(potions.Concat(nonEquipment).Concat(equipment))
                    ?? TryArrange(potions.Concat(nonEquipment).Concat(equipment
                        .OrderByDescending(i => i.Definition!.Height)
                        .ThenByDescending(i => i.Definition!.Width)
                        .ThenBy(Order)))
                    ?? throw new InvalidOperationException($"The items of the store of {merchant.Designation} ({merchant.Number}) don't fit into it.");

        foreach (var (item, slot) in slots)
        {
            item.ItemSlot = slot;
        }
    }

    private static List<(Item Item, byte Slot)>? TryArrange(IEnumerable<Item> items)
    {
        var grid = new StoreGrid();
        var result = new List<(Item Item, byte Slot)>();
        foreach (var item in items)
        {
            if (grid.FindFreeSlot(item.Definition!) is not { } slot)
            {
                return null;
            }

            grid.Mark(slot, item.Definition!);
            result.Add((item, slot));
        }

        return result;
    }

    private static bool AddOption(IContext context, Item item, ItemOptionType optionType, int level)
    {
        if (item.Definition is null || item.ItemOptions.Any(o => o.ItemOption?.OptionType == optionType))
        {
            return false;
        }

        var option = item.Definition.PossibleItemOptions.SelectMany(o => o.PossibleOptions).FirstOrDefault(o => o.OptionType == optionType);
        if (option is null)
        {
            return false;
        }

        var link = context.CreateNew<ItemOptionLink>();
        link.ItemOption = option;
        link.Level = level;
        item.ItemOptions.Add(link);
        return true;
    }

    private static List<PotionOffer> CreatePotions()
    {
        // Price of one piece.
        const int apple = 10;
        const int small = 50;
        const int medium = 250;
        const int large = 1000;
        const int antidote = 50;
        const int largeShield = 3000;
        const int largeComplex = 5000;

        byte[] packs = [1, 10, 50, 255];
        var potions = new List<PotionOffer>();

        // One row per size: healing potions on the left, mana potions on the right.
        foreach (var (healing, mana, price) in new (short, short, int)[] { (1, 4, small), (2, 5, medium), (3, 6, large) })
        {
            potions.AddRange(packs.Select(p => new PotionOffer(healing, p, price)));
            potions.AddRange(packs.Select(p => new PotionOffer(mana, p, price)));
        }

        // These stack up to 3 pieces.
        potions.Add(new PotionOffer(0, 3, apple));
        potions.Add(new PotionOffer(8, 3, antidote));
        potions.Add(new PotionOffer(37, 3, largeShield));
        potions.Add(new PotionOffer(40, 3, largeComplex));
        return potions;
    }

    private static List<StoreAddition> CreateAdditions()
    {
        const short elfLala = AddElfSetsToElfLalaPlugIn.ElfLalaNumber;
        const short izabel = 245;
        const short zienna = 246;
        const short pasi = 254;
        const short rhea = 416;
        const short marce = 417;
        const short alex = 230;
        const short bolo = 578;

        const byte orbs = 12;
        const byte scrolls = 15;

        var additions = new List<StoreAddition>();
        void Add(short merchant, byte group, params short[] numbers) => additions.AddRange(numbers.Select(n => new StoreAddition(merchant, group, n)));

        // Fairy Elf: Greater Damage, Penetration, Ice Arrow.
        Add(elfLala, orbs, 10, 17, 18);

        // Dark Knight: Greater Fortitude, Death Stab, Rageful Blow; Magic Gladiator: Fire Slash.
        Add(pasi, orbs, 14, 19, 12, 16);

        // Dark Wizard: Evil Spirit, Hellfire, Aqua Beam, Soul Barrier, Cometfall, Teleport Ally, Inferno, Ice Storm,
        // Decay, Nova, Wizardry Enhance; Magic Gladiator: Gigantic Storm.
        Add(izabel, scrolls, 8, 9, 11, 15, 12, 14, 13, 17, 16, 18, 28, 29);

        // Summoner: Sleep, Damage Reflection, Berserker, Lightning Shock, Weakness, Innovation; and the books.
        Add(marce, scrolls, 24, 22, 23, 21, 26, 27);
        Add(rhea, 5, 21, 22, 23);

        // Rage Fighter (Lorencia): the skills, the first glove and the Sacred set (it has no gloves), which follows
        // Plate like the Dragon set in Devias. Dark Lord: the first scepter.
        Add(alex, scrolls, 36, 30, 32, 35, 31, 33, 34);
        Add(alex, 0, 32);
        Add(alex, 2, 8);
        foreach (byte group in new byte[] { 7, 8, 9, 11 })
        {
            Add(alex, group, 59);
        }

        // Dark Lord (Devias): the Light Plate set, which follows Scale, next to the Dragon set.
        foreach (byte group in new byte[] { 7, 8, 9, 10, 11 })
        {
            Add(zienna, group, 25);
        }

        // Rage Fighter (Karutan): the next glove, next to the other weapons of this level.
        Add(bolo, 0, 33);

        return additions;
    }

    /// <summary>
    /// A potion which every potion store sells.
    /// </summary>
    /// <param name="Number">The number of the potion in the group 14.</param>
    /// <param name="Quantity">The number of pieces.</param>
    /// <param name="PricePerPiece">The price of one piece.</param>
    public readonly record struct PotionOffer(short Number, byte Quantity, int PricePerPiece);

    /// <summary>
    /// An item which is added to the store of a merchant.
    /// </summary>
    /// <param name="MerchantNumber">The number of the merchant (monster definition).</param>
    /// <param name="Group">The group of the item.</param>
    /// <param name="Number">The number of the item.</param>
    public readonly record struct StoreAddition(short MerchantNumber, byte Group, short Number);

    /// <summary>
    /// The occupied places of a store.
    /// </summary>
    private sealed class StoreGrid
    {
        private readonly bool[] _occupied = new bool[StoreColumns * StoreRows];

        public void Mark(int slot, ItemDefinition definition)
        {
            var (row, column) = (slot / StoreColumns, slot % StoreColumns);
            for (var r = row; r < Math.Min(row + definition.Height, StoreRows); r++)
            {
                for (var c = column; c < Math.Min(column + definition.Width, StoreColumns); c++)
                {
                    this._occupied[(r * StoreColumns) + c] = true;
                }
            }
        }

        public byte? FindFreeSlot(ItemDefinition definition)
        {
            for (var row = 0; row + definition.Height <= StoreRows; row++)
            {
                for (var column = 0; column + definition.Width <= StoreColumns; column++)
                {
                    if (this.IsFree(row, column, definition.Width, definition.Height))
                    {
                        return (byte)((row * StoreColumns) + column);
                    }
                }
            }

            return null;
        }

        public bool IsFreeAt(int slot, ItemDefinition definition)
        {
            var (row, column) = (slot / StoreColumns, slot % StoreColumns);
            return row + definition.Height <= StoreRows
                   && column + definition.Width <= StoreColumns
                   && this.IsFree(row, column, definition.Width, definition.Height);
        }

        private bool IsFree(int row, int column, int width, int height)
        {
            for (var r = row; r < row + height; r++)
            {
                for (var c = column; c < column + width; c++)
                {
                    if (this._occupied[(r * StoreColumns) + c])
                    {
                        return false;
                    }
                }
            }

            return true;
        }
    }
}
