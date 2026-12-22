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

using OpenWave.Desktop.Services;
using Xunit;

namespace OpenWave.Tests.Desktop;

public sealed class SessionTransitionGateTests
{
    [Fact]
    public async Task OverlappingTransitionIsIgnoredAndWaitersResumeAfterUiUpdate()
    {
        var gate = new SessionTransitionGate();
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var states = new List<bool>();
        var secondRan = false;
        var transition = gate.RunAsync(() => release.Task, () => states.Add(gate.IsActive),
            error => throw new InvalidOperationException("Unexpected failure", error));

        Assert.True(gate.IsActive);

        var waiting = gate.WaitAsync(TestContext.Current.CancellationToken);

        Assert.False(waiting.IsCompleted);
        await gate.RunAsync(() =>
        {
            secondRan = true;

            return Task.CompletedTask;
        },
            () => states.Add(gate.IsActive),
            _ =>
            {
                // No failure callback behavior is needed for this test.
            });
        Assert.False(secondRan);
        release.SetResult(true);
        await transition;
        await waiting;
        Assert.False(gate.IsActive);
        Assert.Equal(new[] { true, false }, states);
    }

    [Fact]
    public async Task FailureIsReportedAndGateCanBeReused()
    {
        var gate = new SessionTransitionGate();
        var failure = new IOException("Recording failed");

        Exception? reported = null;
        var states = new List<bool>();

        await gate.RunAsync(() => Task.FromException(failure), () => states.Add(gate.IsActive),
            error => reported = error);
        Assert.Same(failure, reported);
        Assert.False(gate.IsActive);
        Assert.Equal(new[] { true, false }, states);

        var ran = false;

        await gate.RunAsync(() =>
        {
            ran = true;

            return Task.CompletedTask;
        },
            () =>
            {
                // State changes are not observed in this test.
            },
            _ =>
            {
                // No failure callback behavior is needed for this test.
            });
        Assert.True(ran);
    }

    [Fact]
    public async Task CancellingAWaitDoesNotCancelTheTransition()
    {
        var gate = new SessionTransitionGate();
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var transition = gate.RunAsync(() => release.Task,
            () =>
            {
                // State changes are not observed in this test.
            },
            _ =>
            {
                // No failure callback behavior is needed for this test.
            });
        using var cts = new CancellationTokenSource();
        var waiting = gate.WaitAsync(cts.Token);

        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        Assert.True(gate.IsActive);
        release.SetResult(true);
        await transition;
        Assert.False(gate.IsActive);
    }
}
