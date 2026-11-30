// <copyright file="AddElfSetsToElfLalaPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Adds the Wind and Spirit sets to the store of Elf Lala in Noria. The Fairy Elf starts in Noria, where she could
/// only buy the Vine and Silk sets; the Spirit set was only sold in Elbeland. Each piece is put in the first free
/// place of the store, so it works with a store which was changed in the admin panel.
/// </summary>
[PlugIn]
[Display(Name = PlugInName, Description = PlugInDescription)]
[Guid("5D192454-5D68-431E-B0FD-D8C02A123F64")]
public class AddElfSetsToElfLalaPlugIn : UpdatePlugInBase
{
    /// <summary>
    /// The plug-in name.
    /// </summary>
    public const string PlugInName = "Add the Wind and Spirit sets to Elf Lala";

    /// <summary>
    /// The plug-in description.
    /// </summary>
    public const string PlugInDescription = "Elf Lala in Noria also sells the Wind and Spirit sets (+0), so that the Fairy Elf can get a better set without leaving Noria.";

    /// <summary>
    /// The number of Elf Lala.
    /// </summary>
    public const short ElfLalaNumber = 242;

    /// <summary>
    /// The columns of the store of a merchant.
    /// </summary>
    public const int StoreColumns = 8;

    /// <summary>
    /// The rows of the store of a merchant.
    /// </summary>
    public const int StoreRows = 15;

    /// <summary>
    /// The numbers of the sets which are added: Wind and Spirit.
    /// </summary>
    public static readonly short[] SetNumbers = [12, 13];

    /// <summary>
    /// The item groups of the set pieces: helm, armor, pants, gloves and boots.
    /// </summary>
    public static readonly byte[] SetGroups = [7, 8, 9, 10, 11];

    /// <inheritdoc />
    public override string Name => PlugInName;

    /// <inheritdoc />
    public override string Description => PlugInDescription;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => false;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    protected override ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        var store = gameConfiguration.Monsters.FirstOrDefault(m => m.Number == ElfLalaNumber)?.MerchantStore;
        if (store is null)
        {
            return default;
        }

        var occupied = new bool[StoreColumns * StoreRows];
        foreach (var item in store.Items.Where(i => i.Definition is not null))
        {
            Mark(occupied, item.ItemSlot, item.Definition!.Width, item.Definition.Height);
        }

        foreach (var setNumber in SetNumbers)
        {
            foreach (var group in SetGroups)
            {
                var definition = gameConfiguration.Items.FirstOrDefault(i => i.Group == group && i.Number == setNumber);
                if (definition is null || store.Items.Any(i => i.Definition == definition))
                {
                    continue;
                }

                if (FindFreeSlot(occupied, definition.Width, definition.Height) is not { } slot)
                {
                    return default;
                }

                var item = context.CreateNew<Item>();
                item.Definition = definition;
                item.Durability = definition.Durability;
                item.ItemSlot = slot;
                store.Items.Add(item);
                Mark(occupied, slot, definition.Width, definition.Height);
            }
        }

        return default;
    }

    private static void Mark(bool[] occupied, int slot, int width, int height)
    {
        var (row, column) = (slot / StoreColumns, slot % StoreColumns);
        for (var r = row; r < Math.Min(row + height, StoreRows); r++)
        {
            for (var c = column; c < Math.Min(column + width, StoreColumns); c++)
            {
                occupied[(r * StoreColumns) + c] = true;
            }
        }
    }

    private static byte? FindFreeSlot(bool[] occupied, int width, int height)
    {
        for (var row = 0; row + height <= StoreRows; row++)
        {
            for (var column = 0; column + width <= StoreColumns; column++)
            {
                var free = true;
                for (var r = row; r < row + height && free; r++)
                {
                    for (var c = column; c < column + width && free; c++)
                    {
                        free = !occupied[(r * StoreColumns) + c];
                    }
                }

                if (free)
                {
                    return (byte)((row * StoreColumns) + column);
                }
            }
        }

        return null;
    }
}
