// <copyright file="DowngradedToZeroMixResultTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.DataModel.Configuration.ItemCrafting;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.PlayerActions.Items;
using MUnique.OpenMU.GameLogic.Views.NPC;
using IncreasableItemOption = MUnique.OpenMU.Persistence.BasicModel.IncreasableItemOption;
using Item = MUnique.OpenMU.Persistence.BasicModel.Item;
using ItemCraftingRequiredItem = MUnique.OpenMU.Persistence.BasicModel.ItemCraftingRequiredItem;
using ItemCraftingResultItem = MUnique.OpenMU.Persistence.BasicModel.ItemCraftingResultItem;
using ItemDefinition = MUnique.OpenMU.Persistence.BasicModel.ItemDefinition;
using ItemOptionLink = MUnique.OpenMU.Persistence.BasicModel.ItemOptionLink;
using ItemSlotType = MUnique.OpenMU.Persistence.BasicModel.ItemSlotType;
using SimpleCraftingSettings = MUnique.OpenMU.Persistence.BasicModel.SimpleCraftingSettings;

/// <summary>
/// Tests the <see cref="MixResult.DowngradedToZero"/> of a failed crafting.
/// </summary>
[TestFixture]
public class DowngradedToZeroMixResultTest
{
    /// <summary>
    /// When the crafting fails, the item stays in the chaos machine at +0, with its other options, and the jewel is lost.
    /// </summary>
    [Test]
    public async Task TheItemGoesBackToZeroAndTheJewelIsLostAsync()
    {
        var swordDefinition = new ItemDefinition { Group = 0, Number = 1, Width = 1, Height = 3, Durability = 20, ItemSlot = new ItemSlotType() };
        var jewelDefinition = new ItemDefinition { Group = 14, Number = 13, Width = 1, Height = 1, Durability = 1 };
        var settings = new SimpleCraftingSettings { SuccessPercent = 0 };
        settings.RequiredItems.Add(new ItemCraftingRequiredItem
        {
            Reference = 1,
            MinimumAmount = 1,
            MaximumAmount = 1,
            MinimumItemLevel = 12,
            MaximumItemLevel = 12,
            FailResult = MixResult.DowngradedToZero,
            SuccessResult = MixResult.StaysAsIs,
        });
        var jewelRequirement = new ItemCraftingRequiredItem { MinimumAmount = 1, MaximumAmount = 1, FailResult = MixResult.Disappear };
        jewelRequirement.PossibleItems.Add(jewelDefinition);
        settings.RequiredItems.Add(jewelRequirement);
        settings.ResultItems.Add(new ItemCraftingResultItem { Reference = 1, AddLevel = 1 });

        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var sword = new Item { Definition = swordDefinition, Level = 12, HasSkill = true, Durability = 10 };
        sword.ItemOptions.Add(new ItemOptionLink { ItemOption = new IncreasableItemOption { OptionType = ItemOptionTypes.Luck } });
        await player.TemporaryStorage!.AddItemAsync(0, sword).ConfigureAwait(false);
        await player.TemporaryStorage!.AddItemAsync(3, new Item { Definition = jewelDefinition, Durability = 1 }).ConfigureAwait(false);

        var (result, _) = await new SimpleItemCraftingHandler(settings).DoMixAsync(player, 0).ConfigureAwait(false);

        Assert.That(result, Is.EqualTo(CraftingResult.Failed));
        Assert.That(player.TemporaryStorage.Items, Is.EquivalentTo(new[] { sword }));
        Assert.That(sword.Level, Is.Zero);
        Assert.That(sword.HasSkill, Is.True);
        Assert.That(sword.ItemOptions, Has.Count.EqualTo(1));
        Assert.That(sword.Durability, Is.GreaterThan(0));
    }
}
