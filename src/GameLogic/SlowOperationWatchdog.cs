// <copyright file="SlowOperationWatchdog.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic;

using System.Diagnostics;
using System.Threading;

/// <summary>
/// Logs a warning when an operation takes too long, and repeats it while the operation keeps running.
/// It tells which operation got stuck, and at which step, without a memory dump of the server.
/// </summary>
/// <example>
/// <code>
/// using var watchdog = new SlowOperationWatchdog(logger, "leaving the game of session 1", "removing from the map");
/// await RemoveFromMapAsync();
/// watchdog.Phase = "saving";
/// await SaveAsync();
/// </code>
/// </example>
public sealed class SlowOperationWatchdog : IDisposable
{
    /// <summary>
    /// The time after which an operation is reported as slow.
    /// </summary>
    public static readonly TimeSpan DefaultThreshold = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The time between the warnings while the operation keeps running.
    /// </summary>
    public static readonly TimeSpan DefaultRepeatInterval = TimeSpan.FromMinutes(1);

    private readonly ILogger _logger;

    private readonly string _operation;

    private readonly Stopwatch _stopwatch = Stopwatch.StartNew();

    private readonly Timer _timer;

    private volatile string _phase;

    private int _warnings;

    /// <summary>
    /// Initializes a new instance of the <see cref="SlowOperationWatchdog"/> class.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="operation">The description of the operation.</param>
    /// <param name="phase">The first step of the operation.</param>
    /// <param name="threshold">The time after which the operation is reported as slow; <see cref="DefaultThreshold"/> when not set.</param>
    /// <param name="repeatInterval">The time between the warnings; <see cref="DefaultRepeatInterval"/> when not set.</param>
    public SlowOperationWatchdog(ILogger logger, string operation, string phase = "", TimeSpan? threshold = null, TimeSpan? repeatInterval = null)
    {
        this._logger = logger;
        this._operation = operation;
        this._phase = phase;
        this._timer = new Timer(this.OnElapsed, null, threshold ?? DefaultThreshold, repeatInterval ?? DefaultRepeatInterval);
    }

    /// <summary>
    /// Gets or sets the current step of the operation, which is named in the warnings.
    /// </summary>
    public string Phase
    {
        get => this._phase;
        set => this._phase = value;
    }

    /// <summary>
    /// Gets the number of warnings which were logged.
    /// </summary>
    public int Warnings => Volatile.Read(ref this._warnings);

    /// <inheritdoc />
    public void Dispose()
    {
        this._timer.Dispose();
        if (this.Warnings > 0)
        {
            this._logger.LogWarning(
                "Slow operation finished after {Elapsed:N1} s: {Operation}, last step: {Phase}.",
                this._stopwatch.Elapsed.TotalSeconds,
                this._operation,
                this._phase);
        }
    }

    private void OnElapsed(object? state)
    {
        Interlocked.Increment(ref this._warnings);
        this._logger.LogWarning(
            "Operation still running after {Elapsed:N0} s: {Operation}, at step: {Phase}.",
            this._stopwatch.Elapsed.TotalSeconds,
            this._operation,
            this._phase);
    }
}
