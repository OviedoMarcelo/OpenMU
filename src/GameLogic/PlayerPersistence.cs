// <copyright file="PlayerPersistence.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic;

using System.Threading;
using MUnique.OpenMU.Persistence;
using Nito.AsyncEx;

/// <summary>
/// Serializes the context mutations of a <see cref="Player"/> against its progress saves.
/// </summary>
/// <remarks>
/// The periodic progress save (<see cref="PlugIns.PeriodicSaveProgressPlugIn"/>) runs on an
/// independent timer flow. Action handlers mutate tracked entities with plain field/collection
/// writes (e.g. crafting toggling <c>item.ItemOptions</c>) which bypass the persistence context's
/// own lock; if such a mutation runs while <see cref="IContext.SaveChangesAsync"/> enumerates the
/// change tracker, the save throws (collection-modified / DbUpdateConcurrency) and every following
/// save fails too, so the whole session is lost on relog. Serializing the packet handler funnel
/// and the save against each other closes that window. The lock is re-entrant per asynchronous
/// flow, so an inline save inside an already-serialized handler does not deadlock.
/// <para>
/// Invariant: never acquire another player's persistence lock (via their
/// <see cref="Player.SaveProgressAsync"/> or <see cref="RunExclusiveAsync{T}"/>) from inside a
/// packet handler, which already holds this player's lock, unless a global lock order is enforced.
/// Today only the trade accept does a cross-player save, and it cannot form a cycle because a trade
/// has a single accepting side (so the A-then-B acquisition order has no concurrent B-then-A
/// counterpart). A second cross-player caller with the opposite order could deadlock.
/// </para>
/// </remarks>
internal sealed class PlayerPersistence
{
    private readonly Player _player;

    private readonly AsyncLock _lock = new();

    /// <summary>
    /// Tracks, per asynchronous flow, whether <see cref="_lock"/> is already held, so the
    /// lock can be re-entered (Nito's <see cref="AsyncLock"/> is not reentrant). It is an instance
    /// field on purpose: reentrancy must be tracked per player, so a flow holding player A's lock
    /// still acquires player B's lock (e.g. during a trade) instead of wrongly skipping it.
    /// </summary>
    private readonly AsyncLocal<bool> _lockHeld = new();

    private volatile bool _evicted;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlayerPersistence"/> class.
    /// </summary>
    /// <param name="player">The player.</param>
    public PlayerPersistence(Player player)
    {
        this._player = player;
    }

    /// <summary>
    /// Gets a value indicating whether the player was evicted, see <see cref="MarkEvictedAsync"/>.
    /// </summary>
    public bool IsEvicted => this._evicted;

    /// <summary>
    /// Marks the player as evicted: it doesn't save anymore. The mark is set while holding the persistence lock,
    /// if it can be taken in time, so that no save of the player is running anymore when this returns.
    /// </summary>
    /// <param name="timeout">The maximum time to wait for the lock.</param>
    /// <returns><c>true</c>, if the lock was taken; <c>false</c>, if a save or an action of the player may still be running.</returns>
    public async ValueTask<bool> MarkEvictedAsync(TimeSpan timeout)
    {
        using var cancellation = new CancellationTokenSource(timeout);
        try
        {
            using var l = await this._lock.LockAsync(cancellation.Token).ConfigureAwait(false);
            this._evicted = true;
            return true;
        }
        catch (OperationCanceledException)
        {
            this._evicted = true;
            return false;
        }
    }

    /// <summary>
    /// Saves the progress of the player.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success of the save operation.</returns>
    public async ValueTask<bool> SaveProgressAsync(CancellationToken cancellationToken = default)
    {
        if (this._player.IsTemplatePlayer)
        {
            return true;
        }

        // So that a save conflict logged by the persistence layer names the affected player.
        using var owner = SaveOwner.Begin($"{this._player} ({this._player.SessionInfo})");
        using var watchdog = new SlowOperationWatchdog(this._player.Logger, $"save of {this._player} ({this._player.SessionInfo})", "waiting for the lock of the player");
        return await this.RunExclusiveAsync(
            () =>
            {
                watchdog.Phase = "saving";
                return this._evicted
                    ? ValueTask.FromResult(false)
                    : this._player.PersistenceContext.SaveChangesAsync(cancellationToken);
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs the given operation while holding this player's persistence lock, so that context
    /// mutations and progress saves for the player never run concurrently.
    /// </summary>
    /// <typeparam name="T">The result type of the operation.</typeparam>
    /// <param name="operation">The operation to run exclusively.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result of the operation.</returns>
    public async ValueTask<T> RunExclusiveAsync<T>(Func<ValueTask<T>> operation, CancellationToken cancellationToken = default)
    {
        if (this._lockHeld.Value)
        {
            return await operation().ConfigureAwait(false);
        }

        using var l = await this._lock.LockAsync(cancellationToken).ConfigureAwait(false);
        this._lockHeld.Value = true;
        try
        {
            return await operation().ConfigureAwait(false);
        }
        finally
        {
            this._lockHeld.Value = false;
        }
    }

    /// <summary>
    /// Runs the given operation while holding this player's persistence lock.
    /// </summary>
    /// <param name="operation">The operation to run exclusively.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A value task which completes when the operation completed.</returns>
    public async ValueTask RunExclusiveAsync(Func<ValueTask> operation, CancellationToken cancellationToken = default)
    {
        if (this._lockHeld.Value)
        {
            await operation().ConfigureAwait(false);
            return;
        }

        using var l = await this._lock.LockAsync(cancellationToken).ConfigureAwait(false);
        this._lockHeld.Value = true;
        try
        {
            await operation().ConfigureAwait(false);
        }
        finally
        {
            this._lockHeld.Value = false;
        }
    }
}
