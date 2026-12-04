// <copyright file="ProgressionRepository.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.EntityFramework.Progression;

using System.Threading;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MUnique.OpenMU.Persistence.Progression;
using Nito.AsyncEx;

/// <summary>
/// Implementation of the <see cref="IProgressionRepository"/> which stores the progression
/// in the <c>progression</c> schema of the configured PostgreSQL database.
/// </summary>
public sealed class ProgressionRepository : IProgressionRepository, IDisposable
{
    /// <summary>
    /// The time to wait before the storage is probed again after a failed attempt.
    /// </summary>
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(30);

    private readonly ILogger<ProgressionRepository> _logger;
    private readonly SetupService? _setupService;
    private readonly AsyncLock _storageLock = new();
    private bool _isStorageReady;
    private DateTime _nextProbeAt = DateTime.MinValue;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProgressionRepository"/> class.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="setupService">The setup service, which notifies about a re-created database.</param>
    public ProgressionRepository(ILogger<ProgressionRepository> logger, SetupService? setupService = null)
    {
        this._logger = logger;
        this._setupService = setupService;
        if (this._setupService is not null)
        {
            this._setupService.DatabaseInitialized += this.OnDatabaseInitializedAsync;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (this._setupService is not null)
        {
            this._setupService.DatabaseInitialized -= this.OnDatabaseInitializedAsync;
        }
    }

    /// <inheritdoc />
    public async ValueTask<IList<AchievementProgress>> LoadAchievementsAsync(IReadOnlyCollection<Guid> ownerIds, CancellationToken cancellationToken = default)
    {
        await this.EnsureAvailableStorageAsync(cancellationToken).ConfigureAwait(false);

        var ids = ownerIds.ToArray();
        await using var context = new ProgressionContext();
        return await context.Achievements
            .AsNoTracking()
            .Where(p => ids.Contains(p.OwnerId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask SaveAchievementsAsync(IEnumerable<AchievementProgress> progress, CancellationToken cancellationToken = default)
    {
        var entries = progress.ToList();
        if (entries.Count == 0)
        {
            return;
        }

        await this.EnsureAvailableStorageAsync(cancellationToken).ConfigureAwait(false);

        await using var context = new ProgressionContext();
        foreach (var group in entries.GroupBy(e => e.OwnerId))
        {
            var achievementIds = group.Select(e => e.AchievementId).ToList();
            var existing = await context.Achievements
                .Where(p => p.OwnerId == group.Key && achievementIds.Contains(p.AchievementId))
                .ToDictionaryAsync(p => p.AchievementId, cancellationToken)
                .ConfigureAwait(false);

            foreach (var entry in group)
            {
                if (existing.TryGetValue(entry.AchievementId, out var stored))
                {
                    stored.AccountId ??= entry.AccountId;
                    stored.Count = entry.Count;
                    stored.CompletedAt = entry.CompletedAt;
                    stored.RewardedAt = entry.RewardedAt;
                }
                else
                {
                    context.Achievements.Add(entry.Clone());
                }
            }
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask<IList<UnlockedTitle>> LoadUnlockedTitlesAsync(IReadOnlyCollection<Guid> ownerIds, CancellationToken cancellationToken = default)
    {
        await this.EnsureAvailableStorageAsync(cancellationToken).ConfigureAwait(false);

        var ids = ownerIds.ToArray();
        await using var context = new ProgressionContext();
        return await context.UnlockedTitles
            .AsNoTracking()
            .Where(t => ids.Contains(t.OwnerId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask<bool> AddUnlockedTitleAsync(UnlockedTitle title, CancellationToken cancellationToken = default)
    {
        await this.EnsureAvailableStorageAsync(cancellationToken).ConfigureAwait(false);

        await using var context = new ProgressionContext();

        // Two game servers may unlock the same account title at the same time, so the database decides.
        var added = await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO progression."UnlockedTitle" ("OwnerId", "TitleId", "UnlockedAt", "Source")
            VALUES ({title.OwnerId}, {title.TitleId}, {title.UnlockedAt}, {title.Source})
            ON CONFLICT DO NOTHING
            """,
            cancellationToken).ConfigureAwait(false);
        return added > 0;
    }

    /// <inheritdoc />
    public async ValueTask<bool> RemoveUnlockedTitleAsync(IReadOnlyCollection<Guid> ownerIds, string titleId, CancellationToken cancellationToken = default)
    {
        await this.EnsureAvailableStorageAsync(cancellationToken).ConfigureAwait(false);

        var ids = ownerIds.ToArray();
        await using var context = new ProgressionContext();
        var removed = await context.UnlockedTitles
            .Where(t => ids.Contains(t.OwnerId) && t.TitleId == titleId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
        return removed > 0;
    }

    /// <inheritdoc />
    public async ValueTask<IList<ActiveTitle>> LoadActiveTitlesAsync(IReadOnlyCollection<Guid> characterIds, CancellationToken cancellationToken = default)
    {
        await this.EnsureAvailableStorageAsync(cancellationToken).ConfigureAwait(false);

        var ids = characterIds.ToArray();
        await using var context = new ProgressionContext();
        return await context.ActiveTitles
            .AsNoTracking()
            .Where(t => ids.Contains(t.CharacterId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask SetActiveTitleAsync(Guid characterId, string? titleId, CancellationToken cancellationToken = default)
    {
        await this.EnsureAvailableStorageAsync(cancellationToken).ConfigureAwait(false);

        await using var context = new ProgressionContext();
        if (titleId is null)
        {
            await context.ActiveTitles
                .Where(t => t.CharacterId == characterId)
                .ExecuteDeleteAsync(cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO progression."ActiveTitle" ("CharacterId", "TitleId")
            VALUES ({characterId}, {titleId})
            ON CONFLICT ("CharacterId") DO UPDATE SET "TitleId" = EXCLUDED."TitleId"
            """,
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask<SeasonPassState> LoadSeasonPassAsync(Guid accountId, string seasonId, CancellationToken cancellationToken = default)
    {
        await this.EnsureAvailableStorageAsync(cancellationToken).ConfigureAwait(false);

        await using var context = new ProgressionContext();
        var progress = await context.SeasonProgress
            .AsNoTracking()
            .Where(p => p.AccountId == accountId && p.SeasonId == seasonId)
            .Select(p => new { p.Experience, p.CappedExperience })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        var claims = await context.SeasonClaims
            .AsNoTracking()
            .Where(c => c.AccountId == accountId && c.SeasonId == seasonId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var isPremium = await context.SeasonPremiums
            .AnyAsync(p => p.AccountId == accountId && p.SeasonId == seasonId, cancellationToken)
            .ConfigureAwait(false);
        return new SeasonPassState(progress?.Experience ?? 0, claims, isPremium, progress?.CappedExperience ?? 0);
    }

    /// <inheritdoc />
    public async ValueTask<long> AddSeasonExperienceAsync(Guid accountId, string seasonId, long experience, long cappedExperience = 0, CancellationToken cancellationToken = default)
    {
        await this.EnsureAvailableStorageAsync(cancellationToken).ConfigureAwait(false);

        await using var context = new ProgressionContext();
        var result = await context.Database.SqlQuery<long>(
            $"""
            INSERT INTO progression."SeasonProgress" ("AccountId", "SeasonId", "Experience", "CappedExperience")
            VALUES ({accountId}, {seasonId}, {experience}, {cappedExperience})
            ON CONFLICT ("AccountId", "SeasonId") DO UPDATE SET
                "Experience" = progression."SeasonProgress"."Experience" + EXCLUDED."Experience",
                "CappedExperience" = progression."SeasonProgress"."CappedExperience" + EXCLUDED."CappedExperience"
            RETURNING "Experience" AS "Value"
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
        return result.FirstOrDefault();
    }

    /// <inheritdoc />
    public async ValueTask<bool> AddSeasonClaimAsync(SeasonClaim claim, CancellationToken cancellationToken = default)
    {
        await this.EnsureAvailableStorageAsync(cancellationToken).ConfigureAwait(false);

        await using var context = new ProgressionContext();

        // The database decides, so that a reward can never be handed out twice.
        var added = await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO progression."SeasonClaim" ("AccountId", "SeasonId", "Level", "IsPremium", "ClaimedAt", "CharacterId")
            VALUES ({claim.AccountId}, {claim.SeasonId}, {claim.Level}, {claim.IsPremium}, {claim.ClaimedAt}, {claim.CharacterId})
            ON CONFLICT DO NOTHING
            """,
            cancellationToken).ConfigureAwait(false);
        return added > 0;
    }

    /// <inheritdoc />
    public async ValueTask RemoveSeasonClaimAsync(SeasonClaim claim, CancellationToken cancellationToken = default)
    {
        await this.EnsureAvailableStorageAsync(cancellationToken).ConfigureAwait(false);

        await using var context = new ProgressionContext();
        await context.SeasonClaims
            .Where(c => c.AccountId == claim.AccountId && c.SeasonId == claim.SeasonId && c.Level == claim.Level && c.IsPremium == claim.IsPremium)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask<bool> AddSeasonPremiumAsync(SeasonPremium premium, CancellationToken cancellationToken = default)
    {
        await this.EnsureAvailableStorageAsync(cancellationToken).ConfigureAwait(false);

        await using var context = new ProgressionContext();
        var added = await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO progression."SeasonPremium" ("AccountId", "SeasonId", "GrantedAt", "GrantedBy")
            VALUES ({premium.AccountId}, {premium.SeasonId}, {premium.GrantedAt}, {premium.GrantedBy})
            ON CONFLICT DO NOTHING
            """,
            cancellationToken).ConfigureAwait(false);
        return added > 0;
    }

    /// <inheritdoc />
    public async ValueTask<IList<PrestigeProgress>> LoadPrestigeAsync(IReadOnlyCollection<Guid> characterIds, CancellationToken cancellationToken = default)
    {
        await this.EnsureAvailableStorageAsync(cancellationToken).ConfigureAwait(false);

        var ids = characterIds.ToArray();
        await using var context = new ProgressionContext();
        return await context.Prestige
            .AsNoTracking()
            .Where(p => ids.Contains(p.CharacterId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask SavePrestigeAsync(PrestigeProgress prestige, CancellationToken cancellationToken = default)
    {
        await this.EnsureAvailableStorageAsync(cancellationToken).ConfigureAwait(false);

        await using var context = new ProgressionContext();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO progression."PrestigeProgress" ("CharacterId", "AccountId", "Level", "Points", "LastPrestigeAt")
            VALUES ({prestige.CharacterId}, {prestige.AccountId}, {prestige.Level}, {prestige.Points}, {prestige.LastPrestigeAt})
            ON CONFLICT ("CharacterId") DO UPDATE SET
                "AccountId" = EXCLUDED."AccountId",
                "Level" = EXCLUDED."Level",
                "Points" = EXCLUDED."Points",
                "LastPrestigeAt" = EXCLUDED."LastPrestigeAt"
            """,
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask<IList<UnlockedCosmeticPiece>> LoadUnlockedCosmeticPiecesAsync(Guid characterId, CancellationToken cancellationToken = default)
    {
        await this.EnsureAvailableStorageAsync(cancellationToken).ConfigureAwait(false);

        await using var context = new ProgressionContext();
        return await context.UnlockedCosmeticPieces
            .AsNoTracking()
            .Where(p => p.CharacterId == characterId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask<bool> AddUnlockedCosmeticPieceAsync(UnlockedCosmeticPiece piece, CancellationToken cancellationToken = default)
    {
        await this.EnsureAvailableStorageAsync(cancellationToken).ConfigureAwait(false);

        await using var context = new ProgressionContext();

        // A game master and a reward may unlock the same piece at the same time, so the database decides.
        var added = await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO progression."UnlockedCosmeticPiece" ("CharacterId", "PieceNumber", "UnlockedAt", "Source")
            VALUES ({piece.CharacterId}, {piece.PieceNumber}, {piece.UnlockedAt}, {piece.Source})
            ON CONFLICT DO NOTHING
            """,
            cancellationToken).ConfigureAwait(false);
        return added > 0;
    }

    /// <inheritdoc />
    public async ValueTask<bool> RemoveUnlockedCosmeticPieceAsync(Guid characterId, short pieceNumber, CancellationToken cancellationToken = default)
    {
        await this.EnsureAvailableStorageAsync(cancellationToken).ConfigureAwait(false);

        await using var context = new ProgressionContext();
        await context.WornCosmeticPieces
            .Where(p => p.CharacterId == characterId && p.PieceNumber == pieceNumber)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
        var removed = await context.UnlockedCosmeticPieces
            .Where(p => p.CharacterId == characterId && p.PieceNumber == pieceNumber)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
        return removed > 0;
    }

    /// <inheritdoc />
    public async ValueTask<int> RemoveCosmeticPiecesOfAllCharactersAsync(IReadOnlyCollection<short> pieceNumbers, CancellationToken cancellationToken = default)
    {
        await this.EnsureAvailableStorageAsync(cancellationToken).ConfigureAwait(false);

        await using var context = new ProgressionContext();
        await context.WornCosmeticPieces
            .Where(p => pieceNumbers.Contains(p.PieceNumber))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
        return await context.UnlockedCosmeticPieces
            .Where(p => pieceNumbers.Contains(p.PieceNumber))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask<IList<WornCosmeticPiece>> LoadWornCosmeticPiecesAsync(Guid characterId, CancellationToken cancellationToken = default)
    {
        await this.EnsureAvailableStorageAsync(cancellationToken).ConfigureAwait(false);

        await using var context = new ProgressionContext();
        return await context.WornCosmeticPieces
            .AsNoTracking()
            .Where(p => p.CharacterId == characterId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask SetWornCosmeticPieceAsync(Guid characterId, byte itemSlot, short? pieceNumber, CancellationToken cancellationToken = default)
    {
        await this.EnsureAvailableStorageAsync(cancellationToken).ConfigureAwait(false);

        await using var context = new ProgressionContext();
        if (pieceNumber is not { } number)
        {
            await context.WornCosmeticPieces
                .Where(p => p.CharacterId == characterId && p.ItemSlot == itemSlot)
                .ExecuteDeleteAsync(cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO progression."WornCosmeticPiece" ("CharacterId", "ItemSlot", "PieceNumber")
            VALUES ({characterId}, {itemSlot}, {number})
            ON CONFLICT ("CharacterId", "ItemSlot") DO UPDATE SET "PieceNumber" = EXCLUDED."PieceNumber"
            """,
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask<bool> TryAddEventClaimsAsync(IReadOnlyCollection<EventClaim> claims, CancellationToken cancellationToken = default)
    {
        await this.EnsureAvailableStorageAsync(cancellationToken).ConfigureAwait(false);

        await using var context = new ProgressionContext();
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        // The database decides, so that two players of the same household who click at the same time can't both get it.
        foreach (var claim in claims)
        {
            var added = await context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO progression."EventClaim" ("Key", "ClaimedAt", "AccountId", "CharacterId")
                VALUES ({claim.Key}, {claim.ClaimedAt}, {claim.AccountId}, {claim.CharacterId})
                ON CONFLICT DO NOTHING
                """,
                cancellationToken).ConfigureAwait(false);
            if (added == 0)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return false;
            }
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <inheritdoc />
    public async ValueTask<DateTime?> GetVipEndAsync(Guid accountId, CancellationToken cancellationToken = default)
    {
        await this.EnsureAvailableStorageAsync(cancellationToken).ConfigureAwait(false);

        await using var context = new ProgressionContext();
        return await context.VipPeriods
            .Where(p => p.AccountId == accountId)
            .MaxAsync(p => (DateTime?)p.EndsAt, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask<DateTime?> ExtendVipAsync(Guid accountId, TimeSpan duration, string source, DateTime nowUtc, CancellationToken cancellationToken = default)
    {
        await this.EnsureAvailableStorageAsync(cancellationToken).ConfigureAwait(false);

        await using var context = new ProgressionContext();
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        // Two periods of the same account are added one after the other, so that both count.
        var lockKey = accountId.ToString();
        await context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext({lockKey}))", cancellationToken).ConfigureAwait(false);
        var currentEnd = await context.VipPeriods
            .Where(p => p.AccountId == accountId)
            .MaxAsync(p => (DateTime?)p.EndsAt, cancellationToken)
            .ConfigureAwait(false);
        var start = currentEnd is { } end && end > nowUtc ? end : nowUtc;
        var newEnd = start + duration;
        var added = await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO progression."VipPeriod" ("Source", "AccountId", "StartsAt", "EndsAt", "CreatedAt")
            VALUES ({source}, {accountId}, {start}, {newEnd}, {nowUtc})
            ON CONFLICT DO NOTHING
            """,
            cancellationToken).ConfigureAwait(false);
        if (added == 0)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return null;
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return newEnd;
    }

    private async ValueTask EnsureAvailableStorageAsync(CancellationToken cancellationToken)
    {
        if (this._isStorageReady)
        {
            return;
        }

        if (DateTime.UtcNow < this._nextProbeAt)
        {
            throw new InvalidOperationException("The progression storage is not available. Please check the database connection.");
        }

        using var l = await this._storageLock.LockAsync(cancellationToken).ConfigureAwait(false);
        if (this._isStorageReady)
        {
            return;
        }

        try
        {
            await using var context = new ProgressionContext();
            await context.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
            this._isStorageReady = true;
        }
        catch (Exception ex)
        {
            this._nextProbeAt = DateTime.UtcNow + RetryDelay;
            this._logger.LogWarning(ex, "The progression storage is not available (yet).");
            throw new InvalidOperationException("The progression storage is not available. Please check the database connection.", ex);
        }
    }

    private ValueTask OnDatabaseInitializedAsync()
    {
        this._isStorageReady = false;
        return ValueTask.CompletedTask;
    }
}
