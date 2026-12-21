/*
 * This file is part of OpenWave P2P Radio <https://github.com/StevenJDH/OpenWave-P2P-Radio>.
 * Copyright (C) 2026-2027 Steven Jenkins De Haro.
 *
 * OpenWave P2P Radio is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * OpenWave P2P Radio is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with OpenWave P2P Radio.  If not, see <http://www.gnu.org/licenses/>.
 */

using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Xunit;

namespace OpenWave.Tests.Headless;

/// <summary>
/// Waits for a service to report readiness before checking its public state.
/// </summary>
internal sealed class HeadlessServiceLog(string readyMessage) : ILoggerProvider, ILogger
{
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal ConcurrentQueue<string> Messages { get; } = new();

    public ILogger CreateLogger(string categoryName) => this;
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;
    public void Dispose() { }

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        string message = formatter(state, exception);

        Messages.Enqueue(message);

        if (message.StartsWith(readyMessage, StringComparison.Ordinal))
        {
            _ready.TrySetResult();
        }
    }

    internal async Task RunUntilReadyAsync(Func<CancellationToken, Task> start, Func<Task> check)
    {
        var ct = TestContext.Current.CancellationToken;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var service = start(stop.Token);

        try
        {
            var completed = await Task.WhenAny(service, _ready.Task).WaitAsync(TimeSpan.FromSeconds(15), ct);

            if (completed == service)
            {
                await service;
                Assert.Fail("Service stopped before reporting readiness.");
            }

            await check();
        }
        finally
        {
            await stop.CancelAsync();

            try
            {
                await service.WaitAsync(TimeSpan.FromSeconds(10), ct);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested && !ct.IsCancellationRequested)
            {
                // Both services wait on a cancellable timer while idle.
            }
        }
    }
}
