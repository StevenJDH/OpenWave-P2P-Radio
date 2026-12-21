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


// Ignore Spelling: Pcm Decodable

using OpenWave.Audio;
using OpenWave.Audio.Capture;
using Xunit;

namespace OpenWave.Tests.Audio;

public sealed class AudioEngineSessionTests
{
    [Fact]
    public async Task UnsupportedStereoRetriesMonoOnTheSelectedInput()
    {
        var backend = new MemoryAudioBackend
        {
            Inputs = [new("mic", "Default", "Memory", true), new("usb", "USB", "Memory", false, 44100, 2)]
        };
        backend.Failures.Enqueue(new InvalidOperationException("Unsupported stream configuration"));
        await using var engine = new AudioEngine(backend);

        await engine.StartAsync(true, TestContext.Current.CancellationToken, "usb");

        Assert.False(engine.InputDeviceFallbackUsed);
        Assert.Equal(1, backend.Stops);
        Assert.Collection(backend.Attempts,
            first => Assert.Equal((true, 44100, 2, "usb"), first),
            second => Assert.Equal((true, 44100, 1, "usb"), second));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MissingInputUsesDefaultEvenIfEnumerationFails(bool fail)
    {
        var backend = new MemoryAudioBackend { FailEnumeration = fail };
        await using var engine = new AudioEngine(backend);

        await engine.StartAsync(true, TestContext.Current.CancellationToken, "disconnected");
        Assert.True(engine.InputDeviceFallbackUsed);
        Assert.Equal("mic", Assert.Single(backend.Attempts).Device);
    }

    [Fact]
    public async Task StartupFailureReleasesTheDeviceAfterEveryRejectedFormat()
    {
        var backend = new MemoryAudioBackend();
        var formats = AudioCaptureFormatSelection.CreateCandidates(48000, 1);

        foreach (var _ in formats)
        {
            backend.Failures.Enqueue(new InvalidOperationException("Stream configuration not supported"));
        }

        await using var engine = new AudioEngine(backend);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => engine.StartAsync(true, TestContext.Current.CancellationToken));

        Assert.Contains("No supported microphone capture format", error.Message);
        Assert.Equal(formats.Count, backend.Stops);
        Assert.False(engine.PlaybackAvailable);
    }

    [Fact]
    public async Task PermissionFailureIsNotRetriedAndCancelledStartupNeverOpensTheDevice()
    {
        var backend = new MemoryAudioBackend { FailDefaults = true };
        backend.Failures.Enqueue(new UnauthorizedAccessException("Microphone access denied."));
        await using var engine = new AudioEngine(backend);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => engine.StartAsync(true, new CancellationToken(true)));
        Assert.Empty(backend.Attempts);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => engine.StartAsync(true, TestContext.Current.CancellationToken));
        Assert.Single(backend.Attempts);
        Assert.Equal(1, backend.Stops);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CaptureDeliversPacedPcmAndDecodableOpusAndReturnsInputBuffers(bool tone)
    {
        var backend = new MemoryAudioBackend { CaptureTone = tone };
        await using var engine = new AudioEngine(backend);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        stop.CancelAfter(TimeSpan.FromSeconds(10));
        engine.ConfigureNoiseGate(tone, -70);
        engine.ConfigureNoiseSuppression(false, 80);
        await engine.StartAsync(true, stop.Token);
        var audible = false;
        var count = 0;
        var frames = new List<short[]>();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => engine.CaptureAsync(opus =>
        {
            var decoded = engine.Decode(opus);

            Assert.Equal(AudioEngine.FrameSamples, decoded.Length);
            audible |= Array.Exists(decoded, sample => sample != 0);

            if (++count >= 8 && (!tone || audible))
            {
                stop.Cancel();
            }

            return Task.CompletedTask;
        }, frames.Add, stop.Token));

        Assert.True(frames.Count >= 8);
        Assert.Equal(tone, frames.Exists(frame => Array.Exists(frame, sample => sample != 0)));
        Assert.Equal(tone, audible);
        Assert.Equal(tone, backend.Returned > 0);
        Assert.False(engine.NoiseGateOpen);
        Assert.False(engine.NoiseSuppressionActive);
    }

    [Theory]
    [InlineData("headphones")]
    [InlineData(null)]
    public async Task OutputChangesAreCoalescedAndUnavailableDevicesSuspendPlayback(string? replacement)
    {
        var ct = TestContext.Current.CancellationToken;
        var backend = new MemoryAudioBackend();
        await using var engine = new AudioEngine(backend);

        engine.Play([1234]);
        Assert.Equal(0, backend.Played);
        await engine.StartAsync(false, ct);
        backend.Output = replacement;
        backend.NotifyOutputChange();
        backend.NotifyOutputChange();
        await engine.RefreshPlaybackOutputAsync(ct);
        await Task.Delay(300, ct);
        await engine.RefreshPlaybackOutputAsync(ct);
        await engine.RefreshPlaybackOutputAsync(ct);
        engine.Play([short.MinValue, 0]);

        Assert.Equal(replacement is not null, engine.PlaybackAvailable);
        if (replacement is null)
        {
            Assert.Null(backend.LastOutput);
            Assert.Single(backend.Attempts);
        }
        else
        {
            Assert.Equal(2, backend.Attempts.Count);
            Assert.Equal(replacement, backend.Attempts[^1].Device);
            Assert.Equal(new float[] { -1, -1, 0, 0 }, backend.LastOutput);
        }
    }
}
