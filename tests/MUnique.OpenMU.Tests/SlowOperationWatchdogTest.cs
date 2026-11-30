// <copyright file="SlowOperationWatchdogTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using MUnique.OpenMU.GameLogic;

/// <summary>
/// Tests the <see cref="SlowOperationWatchdog"/>.
/// </summary>
[TestFixture]
public class SlowOperationWatchdogTest
{
    /// <summary>
    /// A fast operation logs nothing.
    /// </summary>
    [Test]
    public void FastOperationLogsNothing()
    {
        var logger = new RecordingLogger();
        using (new SlowOperationWatchdog(logger, "fast", "step", TimeSpan.FromSeconds(5)))
        {
        }

        Assert.That(logger.Messages, Is.Empty);
    }

    /// <summary>
    /// A slow operation logs a warning with the operation and its current step, and another one when it finishes.
    /// </summary>
    [Test]
    public async Task SlowOperationLogsItsStepAsync()
    {
        var logger = new RecordingLogger();
        using (var watchdog = new SlowOperationWatchdog(logger, "packet C1 05 D4", "waiting for the lock", TimeSpan.FromMilliseconds(50), TimeSpan.FromHours(1)))
        {
            watchdog.Phase = "handling the packet";
            await Task.Delay(500).ConfigureAwait(false);
            Assert.That(watchdog.Warnings, Is.EqualTo(1));
        }

        Assert.That(logger.Messages, Has.Count.EqualTo(2));
        Assert.That(logger.Messages.First(), Does.Contain("still running").And.Contain("packet C1 05 D4").And.Contain("handling the packet"));
        Assert.That(logger.Messages.Last(), Does.Contain("finished"));
    }

    private sealed class RecordingLogger : ILogger
    {
        private readonly ConcurrentQueue<string> _messages = new();

        public IReadOnlyCollection<string> Messages => this._messages.ToArray();

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            this._messages.Enqueue(formatter(state, exception));
        }
    }
}
