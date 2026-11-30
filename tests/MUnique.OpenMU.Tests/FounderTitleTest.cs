// <copyright file="FounderTitleTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.PlugIns.Achievements;
using MUnique.OpenMU.Persistence.Progression;

/// <summary>
/// Tests that the <see cref="FounderExperienceBonusPlugIn"/> gives its title when a character of a founder enters the world.
/// </summary>
[TestFixture]
public class FounderTitleTest
{
    private const string FounderTitleId = "founder-1";

    /// <summary>
    /// The founder plugin runs before the achievements plugin, which starts tracking the player on the same state change.
    /// Before, the title was skipped silently then, so that only a few characters got it.
    /// </summary>
    [Test]
    public async Task TitleIsGivenWhenFounderPlugInRunsFirstAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        player.Account!.RegistrationDate = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);

        var achievements = new AchievementsPlugIn(new InMemoryProgressionRepository())
        {
            Configuration = new AchievementsConfiguration
            {
                Titles = new List<TitleDefinition> { new() { Id = FounderTitleId, Text = "Fundador" } },
                Achievements = new List<AchievementDefinition>(),
            },
        };
        var founder = new FounderExperienceBonusPlugIn
        {
            Configuration = new FounderBonusConfiguration
            {
                CutoffDate = new DateTime(2026, 12, 8, 3, 0, 0, DateTimeKind.Utc),
                BonusMultiplier = 1.05f,
                TitleId = FounderTitleId,
                RequireActiveTitle = true,
            },
        };

        var plugInManager = player.GameContext.PlugInManager;
        plugInManager.RegisterPlugInAtPlugInPoint<IPlayerStateChangedPlugIn>(founder);
        plugInManager.RegisterPlugInAtPlugInPoint<IPlayerStateChangedPlugIn>(achievements);

        // What the player does when it enters the world: the plugins of the state change run in the order of registration.
        await player.PlayerState.TryAdvanceToAsync(PlayerState.EnteredWorld).ConfigureAwait(false);
        await plugInManager.GetPlugInPoint<IPlayerStateChangedPlugIn>()!
            .PlayerStateChangedAsync(player, PlayerState.CharacterSelection, PlayerState.EnteredWorld)
            .ConfigureAwait(false);

        var titles = await achievements.GetTitlesAsync(player).ConfigureAwait(false);
        Assert.That(titles!.Value.Unlocked.Select(t => t.Id), Is.EquivalentTo(new[] { FounderTitleId }));
        Assert.That(achievements.IsTitleActive(player, FounderTitleId), Is.True);
    }
}
