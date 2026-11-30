// <copyright file="GoblinUpgradeFailToZeroPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.ItemCrafting;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// When the +10 to +15 item combination of the Chaos Goblin fails, the item goes back to +0 instead of
/// being destroyed. The jewels and the zen are still lost.
/// </summary>
[PlugIn]
[Display(Name = PlugInName, Description = PlugInDescription)]
[Guid("A3E1B6C2-7F4D-4B8E-9C21-5D0F3E8A7B14")]
public class GoblinUpgradeFailToZeroPlugIn : UpdatePlugInBase
{
    /// <summary>
    /// The plug-in name.
    /// </summary>
    public const string PlugInName = "Failed +10 to +15 combinations go back to +0";

    /// <summary>
    /// The plug-in description.
    /// </summary>
    public const string PlugInDescription = "When the +10 to +15 item combination of the Chaos Goblin fails, the item goes back to +0 instead of being destroyed. The jewels and the zen are still lost.";

    /// <summary>
    /// The numbers of the +10 to +15 item combinations of the Chaos Goblin.
    /// </summary>
    public static readonly byte[] LevelUpgradeCraftingNumbers = [3, 4, 22, 23, 49, 50];

    /// <inheritdoc />
    public override string Name => PlugInName;

    /// <inheritdoc />
    public override string Description => PlugInDescription;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => false;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 11, 30, 18, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    protected override ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        var goblin = gameConfiguration.Monsters.FirstOrDefault(m => m.NpcWindow == NpcWindow.ChaosMachine);
        if (goblin is null)
        {
            return default;
        }

        foreach (var crafting in goblin.ItemCraftings.Where(c => LevelUpgradeCraftingNumbers.Contains(c.Number)))
        {
            // The upgraded item is the requirement which is referenced by the result. The jewels have no reference.
            foreach (var requirement in crafting.SimpleCraftingSettings?.RequiredItems.Where(r => r.Reference > 0) ?? [])
            {
                requirement.FailResult = MixResult.DowngradedToZero;
            }
        }

        return default;
    }
}
