// <copyright file="WebsiteController.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.PlugIns.Achievements;
using MUnique.OpenMU.GameLogic.PlugIns.CashShop;
using MUnique.OpenMU.GameLogic.PlugIns.SeasonPass;
using MUnique.OpenMU.GameLogic.PlugIns.Vip;
using MUnique.OpenMU.GameLogic.PlugIns.WeeklyQuests;
using MUnique.OpenMU.GameServer;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.Progression;
using MUnique.OpenMU.Persistence.WeeklyQuests;
using MUnique.OpenMU.PlugIns;
using MUnique.OpenMU.Web.AdminPanel.Auth;

/// <summary>
/// API for the community website: who is in the game, and the tools of the player's account panel.
/// </summary>
/// <remarks>
/// It only exposes what the game server knows and the database doesn't (the in-memory session state).
/// The website decides which account the signed-in visitor owns, so the API key must never leave the
/// website's server.
/// </remarks>
[Route("api/web/")]
[Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Policy = AdminPolicies.Viewer)]
public class WebsiteController : Controller
{
    /// <summary>
    /// The culture of the texts for the website, e.g. the names of the reward items.
    /// </summary>
    private static readonly CultureInfo WebsiteCulture = CultureInfo.GetCultureInfo("es");

    private readonly IDictionary<int, IGameServer> _gameServers;
    private readonly ILoginServer _loginServer;
    private readonly IPersistenceContextProvider _contextProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="WebsiteController"/> class.
    /// </summary>
    /// <param name="gameServers">The game servers.</param>
    /// <param name="loginServer">The login server.</param>
    /// <param name="contextProvider">The persistence context provider.</param>
    public WebsiteController(IDictionary<int, IGameServer> gameServers, ILoginServer loginServer, IPersistenceContextProvider contextProvider)
    {
        this._gameServers = gameServers;
        this._loginServer = loginServer;
        this._contextProvider = contextProvider;
    }

    /// <summary>
    /// Gets the names of the characters which are currently playing.
    /// </summary>
    /// <returns>The online character names.</returns>
    [HttpGet]
    [Route("online")]
    public async Task<IActionResult> GetOnlineAsync()
    {
        var names = new List<string>();
        foreach (var server in this._gameServers.Values.OfType<GameServer>())
        {
            var players = await server.Context.GetPlayersAsync().ConfigureAwait(false);
            names.AddRange(players.Select(p => p.SelectedCharacter?.Name).OfType<string>());
        }

        return this.Ok(new { characters = names });
    }

    /// <summary>
    /// Gets the session state of an account.
    /// </summary>
    /// <param name="login">The login name of the account.</param>
    /// <returns>
    /// <c>connected</c>: the login server considers the account logged in;
    /// <c>inGame</c>: a game server really has a player of this account.
    /// A connected account which is not in game is a stuck session.
    /// </returns>
    [HttpGet]
    [Route("account/{login}")]
    public async Task<IActionResult> GetAccountAsync(string login)
    {
        var connected = (await this._loginServer.GetSnapshotAsync().ConfigureAwait(false))
            .Keys.Any(k => string.Equals(k, login, StringComparison.OrdinalIgnoreCase));
        var (inGame, character) = await this.FindPlayerAsync(login).ConfigureAwait(false);
        return this.Ok(new { connected, inGame, character });
    }

    /// <summary>
    /// Ends the session of an account: kicks its player, if any, and releases the login.
    /// </summary>
    /// <param name="login">The login name of the account.</param>
    /// <returns>Whether a player was kicked and whether a stuck login was released.</returns>
    [HttpPost]
    [Route("account/{login}/disconnect")]
    [Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Policy = AdminPolicies.Operator)]
    public async Task<IActionResult> DisconnectAccountAsync(string login)
    {
        var kicked = false;
        foreach (var server in this._gameServers.Values)
        {
            kicked |= await server.DisconnectAccountAsync(login).ConfigureAwait(false);
        }

        // Same as the "set offline" button of the admin panel: it also clears a login which has no player.
        var snapshot = await this._loginServer.GetSnapshotAsync().ConfigureAwait(false);
        var released = false;
        foreach (var (name, serverId) in snapshot.Where(e => string.Equals(e.Key, login, StringComparison.OrdinalIgnoreCase)))
        {
            await this._loginServer.LogOffAsync(name, serverId).ConfigureAwait(false);
            released = true;
        }

        return this.Ok(new { kicked, released });
    }

    /// <summary>
    /// Gets the weekly quests of the characters of an account, with their progress in the current week.
    /// </summary>
    /// <param name="login">The login name of the account.</param>
    /// <returns>
    /// <c>enabled</c>: whether the weekly quests plugin is active;
    /// <c>nextResetUtc</c>: when the next week starts;
    /// <c>characters</c>: the quests per character, like they're shown in the game.
    /// </returns>
    /// <remarks>
    /// The progress of a character which is in the game is saved every minute, so it may be a bit behind.
    /// </remarks>
    [HttpGet]
    [Route("account/{login}/weekly-quests")]
    public async Task<IActionResult> GetWeeklyQuestsAsync(string login)
    {
        var context = this._gameServers.Values.OfType<GameServer>().FirstOrDefault()?.Context;
        var plugInId = typeof(WeeklyQuestsPlugIn).GUID;
        if (context is null
            || WeeklyQuestProgressRepositoryRegistry.Current is not { } repository
            || !context.PlugInManager.IsPlugInActive(plugInId)
            || context.Configuration.PlugInConfigurations.FirstOrDefault(c => c.TypeId == plugInId)
                ?.GetConfiguration<WeeklyQuestsConfiguration>(context.PlugInManager.CustomConfigReferenceHandler) is not { } configuration)
        {
            return this.Ok(new { enabled = false });
        }

        using var playerContext = this._contextProvider.CreateNewPlayerContext(context.Configuration);
        var account = await playerContext.GetAccountByLoginNameAsync(login).ConfigureAwait(false);
        if (account is null)
        {
            return this.NotFound();
        }

        var periods = WeeklyPeriod.GetPeriodStarts(DateTime.UtcNow, configuration, context.ServerTimeZone);
        var questsById = configuration.Quests
            .Where(q => !string.IsNullOrWhiteSpace(q.Id))
            .GroupBy(q => q.Id)
            .ToDictionary(g => g.Key, g => g.First());
        var progressPerCharacter = new Dictionary<Guid, Dictionary<string, WeeklyQuestProgress>>();
        foreach (var character in account.Characters)
        {
            var id = character.GetId();
            var loaded = await repository.LoadAsync(id, periods.All).ConfigureAwait(false);

            // Only the progress of the current period of each quest counts.
            progressPerCharacter[id] = loaded
                .Where(p => p.PeriodStart == periods.Get(p.QuestId == WeeklyQuestSelector.AllCompletedBonusId
                    ? QuestPeriod.Weekly
                    : questsById.GetValueOrDefault(p.QuestId)?.Period ?? QuestPeriod.Weekly))
                .GroupBy(p => p.QuestId)
                .ToDictionary(g => g.Key, g => g.First());
        }

        var chapterNames = new Dictionary<string, string>();
        foreach (var chapter in configuration.Chapters.Where(c => !string.IsNullOrWhiteSpace(c.Id)))
        {
            chapterNames.TryAdd(chapter.Id, chapter.Name);
        }

        var characters = account.Characters
            .OrderBy(c => c.CharacterSlot)
            .Select(character =>
            {
                var id = character.GetId();
                var rewardedByOthers = progressPerCharacter
                    .Where(p => p.Key != id)
                    .SelectMany(p => p.Value.Values)
                    .Where(p => p.RewardedAt is not null)
                    .Select(p => p.QuestId)
                    .ToHashSet();
                var info = new WeeklyQuestCharacterInfo(
                    character.CharacterClass,
                    (int)(character.Attributes.FirstOrDefault(a => a.Definition == Stats.Level)?.Value ?? 1),
                    (int)(character.Attributes.FirstOrDefault(a => a.Definition == Stats.Resets)?.Value ?? 0));
                var quests = WeeklyQuestSelector.CreateEntries(configuration, periods, info, progressPerCharacter[id], rewardedByOthers)
                    .Select(e => new
                    {
                        id = e.Quest.Id,
                        name = e.Quest.Name,
                        description = e.Quest.Description,
                        count = e.Count,
                        required = e.Required,
                        completed = e.IsCompleted,
                        rewarded = e.IsRewarded,
                        rewards = e.Quest.GetRewardsText(WebsiteCulture),
                        isBonus = e.Quest.Id == WeeklyQuestSelector.AllCompletedBonusId,
                        category = e.Quest.Category.ToString().ToLowerInvariant(),
                        period = e.Quest.Period.ToString().ToLowerInvariant(),
                        chapter = e.Quest.ChapterId is { } chapterId ? chapterNames.GetValueOrDefault(chapterId) : null,
                        sequential = e.Quest.SequentialObjectives,
                        currentStep = e.CurrentStep,
                        objectives = e.Objectives.Count > 1
                            ? e.Objectives.Select(o => new
                            {
                                text = o.Objective.GetDisplayText(WebsiteCulture),
                                count = o.Count,
                                required = o.Required,
                                done = o.IsDone,
                            }).ToList()
                            : null,
                    })
                    .ToList();
                return new { name = character.Name, quests };
            })
            .ToList();

        var nextResetUtc = WeeklyPeriod.GetNextPeriodStartUtc(periods.Weekly, context.ServerTimeZone);
        var nextDailyResetUtc = WeeklyPeriod.GetNextDailyPeriodStartUtc(periods.Daily, context.ServerTimeZone);
        return this.Ok(new { enabled = true, nextResetUtc, nextDailyResetUtc, characters });
    }

    /// <summary>
    /// Gets the achievements and titles of the characters of an account.
    /// </summary>
    /// <param name="login">The login name of the account.</param>
    /// <returns>
    /// <c>enabled</c>: whether the achievements plugin is active;
    /// <c>characters</c>: the achievements, titles and prestige per character, like the player sees them with /logros, /titulos and /prestigio.
    /// </returns>
    /// <remarks>
    /// The progress of a character which is in the game is saved every minute, so it may be a bit behind.
    /// </remarks>
    [HttpGet]
    [Route("account/{login}/achievements")]
    public async Task<IActionResult> GetAchievementsAsync(string login)
    {
        var context = this._gameServers.Values.OfType<GameServer>().FirstOrDefault()?.Context;
        var plugInId = typeof(AchievementsPlugIn).GUID;
        if (context is null
            || ProgressionRepositoryRegistry.Current is not { } repository
            || !context.PlugInManager.IsPlugInActive(plugInId)
            || context.Configuration.PlugInConfigurations.FirstOrDefault(c => c.TypeId == plugInId)
                ?.GetConfiguration<AchievementsConfiguration>(context.PlugInManager.CustomConfigReferenceHandler) is not { } configuration)
        {
            return this.Ok(new { enabled = false });
        }

        using var playerContext = this._contextProvider.CreateNewPlayerContext(context.Configuration);
        var account = await playerContext.GetAccountByLoginNameAsync(login).ConfigureAwait(false);
        if (account is null)
        {
            return this.NotFound();
        }

        var accountId = account.GetId();
        var characterIds = account.Characters.Select(c => c.GetId()).ToList();
        var ownerIds = characterIds.Append(accountId).ToList();
        var progress = await repository.LoadAchievementsAsync(ownerIds).ConfigureAwait(false);
        var unlockedTitles = await repository.LoadUnlockedTitlesAsync(ownerIds).ConfigureAwait(false);
        var prestige = (await repository.LoadPrestigeAsync(characterIds).ConfigureAwait(false))
            .ToDictionary(p => p.CharacterId);
        var activeTitles = (await repository.LoadActiveTitlesAsync(characterIds).ConfigureAwait(false))
            .ToDictionary(t => t.CharacterId, t => t.TitleId);
        var titlesById = configuration.Titles
            .Where(t => !string.IsNullOrWhiteSpace(t.Id))
            .GroupBy(t => t.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        object? ToJson(string? titleId) => titleId is not null && titlesById.TryGetValue(titleId, out var title)
            ? new { id = title.Id, text = title.Text, color = title.Color }
            : null;

        var characters = account.Characters
            .OrderBy(c => c.CharacterSlot)
            .Select(character =>
            {
                var id = character.GetId();
                var achievements = AchievementsPlugIn.CreateOverview(configuration, progress, id, accountId)
                    .Select(e => new
                    {
                        id = e.Achievement.Id,
                        name = e.Achievement.Name,
                        description = e.Achievement.Description,
                        count = e.Count,
                        required = e.Required,
                        completed = e.IsCompleted,
                        rewarded = e.IsRewarded,
                        account = e.Achievement.Scope == AchievementScope.Account,
                        rewards = e.Achievement.GetRewardsText(WebsiteCulture),
                        title = ToJson(e.Achievement.TitleId),
                    })
                    .ToList();
                var titles = unlockedTitles
                    .Where(t => t.OwnerId == id || t.OwnerId == accountId)
                    .Select(t => t.TitleId)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Select(ToJson)
                    .OfType<object>()
                    .ToList();
                var characterPrestige = prestige.GetValueOrDefault(id);
                return new
                {
                    name = character.Name,
                    activeTitle = ToJson(activeTitles.GetValueOrDefault(id)),
                    titles,
                    achievements,
                    prestige = new { level = characterPrestige?.Level ?? 0, points = characterPrestige?.Points ?? 0 },
                };
            })
            .ToList();

        return this.Ok(new { enabled = true, characters });
    }

    /// <summary>
    /// Gets the running season of the season pass, with the rewards of its levels.
    /// </summary>
    /// <returns>
    /// <c>enabled</c>: whether the season pass plugin is active;
    /// <c>displayName</c>: the configured name of the pass;
    /// <c>pointsName</c>: the configured name of the points (experience) of the pass;
    /// <c>premiumEnabled</c>: whether the premium track is available;
    /// <c>earning</c>: how the experience of the pass is gained;
    /// <c>season</c>: the running season, or <c>null</c> if none is running.
    /// </returns>
    [HttpGet]
    [Route("season-pass")]
    public IActionResult GetSeasonPass()
    {
        if (this.GetRunningSeason() is not { } running)
        {
            return this.Ok(new { enabled = false, season = (object?)null });
        }

        return this.Ok(new
        {
            enabled = true,
            displayName = GetDisplayName(running.Configuration),
            pointsName = GetPointsName(running.Configuration),
            premiumEnabled = running.Configuration.PremiumEnabled,
            earning = ToEarningJson(running.Configuration),
            season = running.Season is null ? null : ToJson(running.Season, running.EndUtc, running.Configuration.PremiumEnabled),
        });
    }

    /// <summary>
    /// Gets the version of the catalog of the cash shop, which the game client downloads from the website.
    /// </summary>
    /// <returns>
    /// <c>enabled</c>: whether the cash shop plugin is active;
    /// <c>version</c>: the version like the client names its folder, e.g. "777.0123.456";
    /// <c>files</c>: the names of the files.
    /// </returns>
    [HttpGet]
    [Route("cash-shop/catalog")]
    public IActionResult GetCashShopCatalog()
    {
        if (this.GetCashShopCatalogFiles() is not { } files)
        {
            return this.Ok(new { enabled = false, version = (string?)null, files = Array.Empty<string>() });
        }

        return this.Ok(new
        {
            enabled = true,
            version = files.Version,
            files = new[] { CashShopCatalogFiles.CategoryFileName, CashShopCatalogFiles.PackageFileName, CashShopCatalogFiles.ProductFileName },
        });
    }

    /// <summary>
    /// Gets a file of the catalog of the cash shop, encoded like the game client expects it (Windows-1252).
    /// </summary>
    /// <param name="fileName">The name of the file, e.g. "IBSPackage.txt".</param>
    /// <returns>The file; not found, if the plugin is not active or the file doesn't exist. The header "X-Catalog-Version" holds the version.</returns>
    [HttpGet]
    [Route("cash-shop/catalog/{fileName}")]
    public IActionResult GetCashShopCatalogFile(string fileName)
    {
        if (this.GetCashShopCatalogFiles() is not { } files || files.GetFile(fileName) is not { } content)
        {
            return this.NotFound();
        }

        this.Response.Headers["X-Catalog-Version"] = files.Version;
        return this.File(CashShopCatalogFiles.Encode(content), "text/plain; charset=windows-1252");
    }

    /// <summary>
    /// Gets the season pass of an account in the running season.
    /// </summary>
    /// <param name="login">The login name of the account.</param>
    /// <returns>
    /// <c>enabled</c>: whether the season pass plugin is active;
    /// <c>displayName</c>: the configured name of the pass;
    /// <c>premiumEnabled</c>: whether the premium track is available;
    /// <c>season</c>: the running season, or <c>null</c> if none is running;
    /// <c>experience</c>, <c>level</c>, <c>premium</c> and <c>claims</c>: the progress of the account;
    /// <c>cappedExperience</c> and <c>cappedLimit</c>: the experience from sources with a weekly limit, and the limit up to now (<c>null</c> without a limit).
    /// </returns>
    /// <remarks>
    /// The experience of an account which is in the game is saved every minute, so it may be a bit behind.
    /// </remarks>
    [HttpGet]
    [Route("account/{login}/season-pass")]
    public async Task<IActionResult> GetAccountSeasonPassAsync(string login)
    {
        if (this.GetRunningSeason() is not { } running || ProgressionRepositoryRegistry.Current is not { } repository)
        {
            return this.Ok(new { enabled = false, season = (object?)null });
        }

        var configuration = running.Configuration;
        var displayName = GetDisplayName(configuration);
        if (running.Season is not { } season)
        {
            return this.Ok(new { enabled = true, displayName, premiumEnabled = configuration.PremiumEnabled, season = (object?)null });
        }

        var context = this._gameServers.Values.OfType<GameServer>().First().Context;
        using var playerContext = this._contextProvider.CreateNewPlayerContext(context.Configuration);
        var account = await playerContext.GetAccountByLoginNameAsync(login).ConfigureAwait(false);
        if (account is null)
        {
            return this.NotFound();
        }

        var state = await repository.LoadSeasonPassAsync(account.GetId(), season.Id).ConfigureAwait(false);
        var vip = VipPlugIn.GetActivePlugIn(context);
        var vipEnd = vip is null ? null : await repository.GetVipEndAsync(account.GetId()).ConfigureAwait(false);
        var isVip = vipEnd > DateTime.UtcNow;
        var cappedLimit = season.GetCappedExperienceLimit(running.ServerTime, configuration.WeeklyCappedExperience);
        return this.Ok(new
        {
            enabled = true,
            displayName,
            premiumEnabled = configuration.PremiumEnabled,
            season = ToJson(season, running.EndUtc, configuration.PremiumEnabled),
            experience = state.Experience,
            level = season.GetLevel(state.Experience),
            premium = (state.IsPremium || (isVip && vip!.Configuration?.IncludesSeasonPassPremium is true)) && configuration.PremiumEnabled,
            vipUntil = isVip ? vipEnd : null,
            claims = state.Claims
                .Where(c => !c.IsPremium || configuration.PremiumEnabled)
                .Select(c => new { level = c.Level, premium = c.IsPremium })
                .ToList(),
            cappedExperience = state.CappedExperience,
            cappedLimit = cappedLimit == long.MaxValue ? (long?)null : cappedLimit,
        });
    }

    private static string GetDisplayName(SeasonPassConfiguration configuration)
    {
        var name = configuration.DisplayName.GetTranslation(WebsiteCulture);
        return string.IsNullOrWhiteSpace(name) ? SeasonPassConfiguration.DefaultDisplayName : name;
    }

    private static string GetPointsName(SeasonPassConfiguration configuration)
    {
        var name = configuration.PointsName.GetTranslation(WebsiteCulture);
        return string.IsNullOrWhiteSpace(name) ? SeasonPassConfiguration.DefaultPointsName : name;
    }

    private static object ToEarningJson(SeasonPassConfiguration configuration) => new
    {
        dailyQuest = configuration.DailyQuestExperience,
        weeklyQuest = configuration.WeeklyQuestExperience,
        onceQuest = configuration.OnceQuestExperience,
        monsterKills = configuration.MonsterKillsPerExperience,
        monsterKillsExperience = configuration.MonsterKillsExperience,
        weeklyCap = configuration.WeeklyCappedExperience,
        countsMuHelper = configuration.CountMuHelperActivity,
        monsters = configuration.MonsterBonuses
            .Where(b => b.Monster is not null && b.Experience > 0)
            .Select(b => new { name = b.Monster!.Designation.GetTranslation(WebsiteCulture), experience = b.Experience })
            .ToList(),
        events = configuration.MiniGameExperience
            .Where(e => e.ParticipationExperience > 0 || e.CompletionExperience > 0)
            .Select(e => new { type = e.MiniGameType.ToString(), participation = e.ParticipationExperience, completion = e.CompletionExperience })
            .ToList(),
        bosses = configuration.BossEncounterExperience
            .Where(b => b.Experience > 0)
            .Select(b => new { name = string.IsNullOrWhiteSpace(b.EncounterName) ? null : b.EncounterName.Trim(), experience = b.Experience })
            .ToList(),
    };

    private static object ToJson(SeasonDefinition season, DateTime endUtc, bool premiumEnabled) => new
    {
        id = season.Id,
        name = season.Name,
        endsUtc = endUtc,
        experiencePerLevel = season.ExperiencePerLevel,
        maximumLevel = season.GetMaximumLevel(),
        levels = season.Levels
            .Where(l => l.Level is >= 1 and <= SeasonDefinition.MaximumLevel)
            .DistinctBy(l => l.Level)
            .OrderBy(l => l.Level)
            .Select(l => new
            {
                level = l.Level,
                free = l.GetRewardsText(false, WebsiteCulture),
                premium = premiumEnabled ? l.GetRewardsText(true, WebsiteCulture) : string.Empty,
            })
            .ToList(),
    };

    /// <summary>
    /// Gets the running season of the season pass.
    /// </summary>
    /// <returns><c>null</c>, if the season pass plugin is not active; otherwise its configuration, the running season (which may be <c>null</c>), its end and the current time of the server.</returns>
    private (SeasonPassConfiguration Configuration, SeasonDefinition? Season, DateTime EndUtc, DateTime ServerTime)? GetRunningSeason()
    {
        var context = this._gameServers.Values.OfType<GameServer>().FirstOrDefault()?.Context;
        var plugInId = typeof(SeasonPassPlugIn).GUID;
        if (context is null
            || !context.PlugInManager.IsPlugInActive(plugInId)
            || context.Configuration.PlugInConfigurations.FirstOrDefault(c => c.TypeId == plugInId)
                ?.GetConfiguration<SeasonPassConfiguration>(context.PlugInManager.CustomConfigReferenceHandler) is not { } configuration)
        {
            return null;
        }

        var serverTime = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, context.ServerTimeZone);
        var season = configuration.GetRunningSeason(serverTime);
        var endUtc = season is null
            ? DateTime.MinValue
            : TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(season.End, DateTimeKind.Unspecified), context.ServerTimeZone);
        return (configuration, season, endUtc, serverTime);
    }

    /// <summary>
    /// Gets the catalog files of the cash shop.
    /// </summary>
    /// <returns>The files; <c>null</c>, if the cash shop plugin is not active.</returns>
    private CashShopCatalogFiles? GetCashShopCatalogFiles()
    {
        var context = this._gameServers.Values.OfType<GameServer>().FirstOrDefault()?.Context;
        return context is not null && CashShopPlugIn.GetActivePlugIn(context) is { } plugIn
            ? plugIn.GetCatalog(context).Files
            : null;
    }

    private async Task<(bool InGame, string? Character)> FindPlayerAsync(string login)
    {
        foreach (var server in this._gameServers.Values.OfType<GameServer>())
        {
            var players = await server.Context.GetPlayersAsync().ConfigureAwait(false);
            var player = players.FirstOrDefault(p => string.Equals(p.Account?.LoginName, login, StringComparison.OrdinalIgnoreCase));
            if (player is not null)
            {
                return (true, player.SelectedCharacter?.Name);
            }
        }

        return (false, null);
    }
}
