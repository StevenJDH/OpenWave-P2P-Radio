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
using System.Net.Sockets;
using OpenWave.Network.Peers;
using Xunit;

namespace OpenWave.Tests.Network;

public sealed class OutboundPeerQueueTests
{
    [Fact]
    public async Task SlowPeerDropsOldestPacketsButDoesNotBlockEnqueue()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var delivered = new ConcurrentQueue<byte>();
        var queue = new OutboundPeerQueue(async (bytes, ct) =>
        {
            var value = bytes.ToArray()[0];

            if (value == 1)
            {
                started.TrySetResult();
                await release.Task.WaitAsync(ct);
            }

            delivered.Enqueue(value);
        }, queueCapacity: 3, maxFrameAge: TimeSpan.FromSeconds(5));

        try
        {
            Assert.True(queue.TryEnqueue(new byte[] { 1 }));
            await started.Task.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

            for (byte i = 2; i <= 8; i++)
            {
                Assert.True(queue.TryEnqueue(new byte[] { i }));
            }

            Assert.Equal(4L, queue.DroppedPackets);
            release.TrySetResult();
            await WaitUntilAsync(() => delivered.Count == 4);
            Assert.Equal(new byte[] { 1, 6, 7, 8 }, delivered.ToArray());
        }
        finally
        {
            queue.Stop();
            await queue.Completion;
        }
    }

    [Fact]
    public async Task ClearingPendingAudioPreservesTheCurrentSendAndAcceptsFreshFrames()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var delivered = new ConcurrentQueue<byte>();
        var drops = 0;
        var queue = new OutboundPeerQueue(async (bytes, ct) =>
        {
            started.TrySetResult();
            await release.Task.WaitAsync(ct);
            delivered.Enqueue(bytes.Span[0]);
        }, callbacks: new OutboundPeerQueue.Callbacks(OnDrop: () => Interlocked.Increment(ref drops)),
            timeProvider: new ManualTimeProvider());

        try
        {
            Assert.True(queue.TryEnqueue(new byte[] { 1 }));
            await started.Task.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
            Assert.True(queue.TryEnqueue(new byte[] { 2 }));
            Assert.True(queue.TryEnqueue(new byte[] { 3 }));

            queue.ClearPending();
            Assert.Equal(2L, queue.DroppedPackets);
            Assert.Equal(2, drops);

            Assert.True(queue.TryEnqueue(new byte[] { 4 }));
            release.TrySetResult();
            await WaitUntilAsync(() => delivered.Count == 2);
            Assert.Equal(new byte[] { 1, 4 }, delivered.ToArray());
        }
        finally
        {
            queue.Stop();
            await queue.Completion;
        }
    }

    [Fact]
    public async Task PerPeerBudgetDropsExcessDataWithoutBlocking()
    {
        var delivered = new ConcurrentQueue<byte>();
        var queue = new OutboundPeerQueue((bytes, _) =>
        {
            delivered.Enqueue(bytes.ToArray()[0]);

            return ValueTask.CompletedTask;
        }, bytesPerSecond: 2, queueCapacity: 8);

        try
        {
            Assert.True(queue.TryEnqueue(new byte[] { 1, 1, 1, 1 }));
            Assert.True(queue.TryEnqueue(new byte[] { 2, 2, 2, 2 }));
            await WaitUntilAsync(() => queue.DroppedPackets == 1);
            Assert.Equal(new byte[] { 1 }, delivered.ToArray());
        }
        finally
        {
            queue.Stop();
            await queue.Completion;
        }
    }

    [Fact]
    public async Task FramesThatWaitTooLongAreDiscardedInsteadOfSentLate()
    {
        var timeProvider = new ManualTimeProvider();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var delivered = new ConcurrentQueue<byte>();
        var queue = new OutboundPeerQueue(async (bytes, ct) =>
        {
            var value = bytes.ToArray()[0];

            if (value == 1)
            {
                entered.TrySetResult();
                await release.Task.WaitAsync(ct);
            }

            delivered.Enqueue(value);
        }, maxFrameAge: TimeSpan.FromMilliseconds(10), timeProvider: timeProvider);

        try
        {
            Assert.True(queue.TryEnqueue(new byte[] { 1 }));
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
            Assert.True(queue.TryEnqueue(new byte[] { 2 }));
            // Advance only after the first send has started and the second frame is queued.
            timeProvider.Advance(TimeSpan.FromMilliseconds(60));
            release.TrySetResult();
            await WaitUntilAsync(() => queue.DroppedPackets == 1);
            Assert.Equal(new byte[] { 1 }, delivered.ToArray());

            // A new frame must still be delivered after the stale frame is discarded.
            Assert.True(queue.TryEnqueue(new byte[] { 3 }));
            await WaitUntilAsync(() => delivered.Count == 2);
            Assert.Equal(new byte[] { 1, 3 }, delivered.ToArray());
            Assert.Equal(1L, queue.DroppedPackets);
        }
        finally
        {
            queue.Stop();
            await queue.Completion;
        }
    }

    [Fact]
    public async Task SuccessfulSendResetsConsecutiveSocketErrors()
    {
        var delivered = new ConcurrentQueue<byte>();
        var queue = new OutboundPeerQueue((bytes, _) =>
        {
            if (bytes.Span[0] == 0)
            {
                return ValueTask.FromException(new SocketException((int)SocketError.NetworkUnreachable));
            }

            delivered.Enqueue(bytes.Span[0]);
            return ValueTask.CompletedTask;
        }, timeProvider: new ManualTimeProvider());

        try
        {
            foreach (byte value in new byte[] { 0, 0, 1, 0, 0, 2 })
            {
                Assert.True(queue.TryEnqueue(new byte[] { value }));
            }

            await WaitUntilAsync(() => delivered.Count == 2 || queue.Completion.IsCompleted);
            Assert.Equal(new byte[] { 1, 2 }, delivered.ToArray());
            Assert.Equal(4L, queue.SendErrors);
            Assert.False(queue.Completion.IsCompleted);
        }
        finally
        {
            queue.Stop();
            await queue.Completion;
        }
    }

    [Fact]
    public async Task ThreeConsecutiveSocketErrorsMarkPeerUnhealthy()
    {
        var unhealthy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var queue = new OutboundPeerQueue((_, _) =>
            ValueTask.FromException(new SocketException((int)SocketError.NetworkUnreachable)),
            callbacks: new OutboundPeerQueue.Callbacks(OnUnhealthy: (_, _) => unhealthy.TrySetResult()));

        try
        {
            for (var i = 0; i < 3; i++)
            {
                Assert.True(queue.TryEnqueue(new byte[] { 42 }));
            }

            await unhealthy.Task.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
            Assert.Equal(3L, queue.SendErrors);
            Assert.False(queue.TryEnqueue(new byte[] { 99 }));
        }
        finally
        {
            queue.Stop();
            await queue.Completion;
        }
    }

    // A monotonic clock that advances only when the test requests it.
    private sealed class ManualTimeProvider : TimeProvider
    {
        private long _timestamp;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Interlocked.Read(ref _timestamp);

        public void Advance(TimeSpan elapsed) => Interlocked.Add(ref _timestamp, elapsed.Ticks);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));

        while (!condition())
        {
            await Task.Delay(10, timeout.Token);
        }
    }
}
