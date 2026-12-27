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

using System.Net;
using System.Net.Sockets;
using OpenWave.Desktop.Services;
using OpenWave.Protocol.Identity;
using OpenWave.Tests.Media;
using Xunit;
using static OpenWave.Tests.Desktop.DesktopSessionFixture;

namespace OpenWave.Tests.Desktop;

public sealed class DesktopBroadcastTests
{
    [Fact]
    public async Task LiveAudioReachesTheTunerAndItsRelayPreservesTheStationIdentity()
    {
        await using var origin = new DesktopSessionFixture();
        await using var listener = new DesktopSessionFixture();
        var caster = origin.Shell;
        var tuner = listener.Shell;

        caster.ShowCasterCommand.Execute(null);
        caster.Station.StationName = "Loopback Radio";
        caster.Caster.NoiseGateEnabled = true;
        caster.Caster.NoiseSuppressionEnabled = false;
        await ExecuteAsync(caster.Caster.GoLiveCommand);
        await origin.WaitUntilAsync(() => caster.ShowMicDetails);

        Assert.Contains("LIVE", caster.PlayingMode);
        Assert.False(caster.CanNavTuner);
        Assert.False(caster.Caster.CanGoLive);
        Assert.Contains("Originated frames", caster.PeerDetails);
        Assert.True(StationInvite.TryParse(caster.Station.Invitation, out var invitation));
        Assert.Equal(origin.Network.CasterPort, invitation!.Port);

        tuner.ShowTunerCommand.Execute(null);
        tuner.Tuner.Invitation = caster.Station.Invitation;
        await ExecuteAsync(tuner.Tuner.JoinCommand);
        await listener.WaitUntilAsync(() => listener.Audio.Audible > 0 && tuner.Tuner.Relay.CanCopy &&
            tuner.ModeBadgeText == "CONNECTED · PLAYING");

        Assert.Equal("● LIVE", tuner.PlayingMode);
        Assert.Equal("Connected. Receiving verified audio and playing.", tuner.ConnectionStatus);
        Assert.Null(tuner.PlayingDetail);
        Assert.Contains("  |  Verified packets: ", tuner.PeerDetails);
        Assert.Contains("  |  Played: ", tuner.PeerDetails);
        Assert.Contains("  |  Concealed: ", tuner.PeerDetails);
        Assert.Contains("Jitter target:", tuner.PeerDetails);
        Assert.False(tuner.CanNavCaster);
        Assert.True(tuner.CanNavDiscover);
        await ExecuteAsync(tuner.Tuner.Relay.CopyInvitationCommand);
        Assert.True(StationInvite.TryParse(listener.Clipboard, out var relay));
        Assert.Equal(invitation.StationId, relay!.StationId);
        Assert.Equal(invitation.PublicKey, relay.PublicKey);
        Assert.NotEqual(invitation.Port, relay.Port);

        await ExecuteAsync(tuner.Tuner.ToggleFavoriteCommand);
        Assert.Single(listener.Favorites.Load());
        await ExecuteAsync(tuner.Tuner.ToggleFavoriteCommand);
        Assert.Empty(listener.Favorites.Load());

        await ExecuteAsync(tuner.StopCommand);
        Assert.Equal("Idle. No connection.", tuner.ConnectionStatus);
        Assert.False(tuner.Tuner.Relay.CanCopy);
        Assert.True(tuner.CanNavCaster);
        Assert.False(tuner.CanStopSession);
        await ExecuteAsync(caster.StopCommand);
        Assert.False(caster.ShowMicDetails);
        Assert.True(caster.CanNavTuner);
        Assert.Equal("READY TO CONNECT", caster.ModeBadgeText);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FailedDeviceStartupReleasesTheSessionAndAllowsARetry(bool capture)
    {
        await using var origin = new DesktopSessionFixture();
        await using var session = new DesktopSessionFixture();
        var shell = session.Shell;
        var start = capture ? shell.Caster.GoLiveCommand : shell.Tuner.JoinCommand;

        if (!capture)
        {
            await ExecuteAsync(origin.Shell.Caster.GoLiveCommand);
            shell.Tuner.Invitation = origin.Shell.Station.Invitation;
        }

        session.Audio.Failures.Enqueue(new UnauthorizedAccessException("Device access denied."));
        await ExecuteAsync(start);
        Assert.Contains("Device access denied", shell.ConnectionStatus);
        Assert.False(shell.CanStopSession);

        await ExecuteAsync(start);
        await session.WaitUntilAsync(() => capture ? session.Audio.Returned > 0 : session.Audio.Audible > 0);
        Assert.True(shell.CanStopSession);
        await ExecuteAsync(shell.StopCommand);
        Assert.True(shell.CanNavCaster);
    }

    [Fact]
    public async Task PortConflictDisablesBroadcastingWithoutOpeningTheMicrophone()
    {
        using var socket = new UdpClient(new IPEndPoint(IPAddress.Any, 0));
        var port = ((IPEndPoint)socket.Client.LocalEndPoint!).Port;
        await using var session = new DesktopSessionFixture(network: new DesktopSessionNetwork { CasterPort = port });
        var shell = session.Shell;

        await ExecuteAsync(shell.Caster.GoLiveCommand);
        Assert.False(shell.CanNavCaster);
        Assert.True(shell.CanNavTuner);
        Assert.False(shell.CanStopSession);
        Assert.Empty(session.Audio.Attempts);
        Assert.NotEmpty(session.Notifications);
    }

    [Fact]
    public async Task ANewInvitationCannotReplaceAnActiveBroadcast()
    {
        await using var session = new DesktopSessionFixture();
        var shell = session.Shell;

        await ExecuteAsync(shell.Caster.GoLiveCommand);
        shell.Tuner.Invitation = shell.Station.Invitation;
        await ExecuteAsync(shell.Tuner.JoinCommand);
        Assert.Contains("still broadcasting", shell.ConnectionStatus);
        Assert.Contains("LIVE", shell.PlayingMode);
        Assert.True(Assert.Single(session.Audio.Attempts).Capture);
        Assert.True(shell.CanStopSession);
    }

    [Fact]
    public async Task LiveAndListenerRecordingsCanBeFinalizedWhileAudioContinues()
    {
        await FfmpegTestRuntime.RequireFfmpegAsync(TestContext.Current.CancellationToken);
        await using var origin = new DesktopSessionFixture();
        await using var listener = new DesktopSessionFixture();
        var caster = origin.Shell.Caster;
        var tuner = listener.Shell.Tuner;

        caster.RecordingFormatIndex = 2;
        caster.RecordingEnabled = true;
        await ExecuteAsync(caster.GoLiveCommand);
        tuner.Invitation = origin.Shell.Station.Invitation;
        tuner.RecordingFormatIndex = 2;
        await ExecuteAsync(tuner.JoinCommand);
        await listener.WaitUntilAsync(() => listener.Audio.Audible > 0);
        tuner.RecordingEnabled = true;
        await ExecuteAsync(tuner.ToggleRecordingCommand);
        var before = listener.Audio.Audible;

        await listener.WaitUntilAsync(() => listener.Audio.Audible >= before + 12);
        tuner.RecordingEnabled = false;
        await ExecuteAsync(tuner.ToggleRecordingCommand);
        caster.RecordingEnabled = false;
        await ExecuteAsync(caster.ToggleRecordingCommand);

        Assert.False(tuner.HasRecordingError, tuner.RecordingError);
        Assert.False(caster.HasRecordingError, caster.RecordingError);
        foreach (var session in new[] { origin, listener })
        {
            Assert.True(session.Shell.CanStopSession);
            string file = Assert.Single(Directory.GetFiles(session.Recordings, "*.wav"));

            Assert.True(new FileInfo(file).Length > 960);
            Assert.Single(Directory.GetFiles(session.Recordings, "*.openwave.json"));
        }

        var after = listener.Audio.Audible;

        await listener.WaitUntilAsync(() => listener.Audio.Audible > after);
    }

    [Fact]
    public async Task RecordingFailureLeavesTheBroadcastRunningAndCanBeRetried()
    {
        await FfmpegTestRuntime.RequireFfmpegAsync(TestContext.Current.CancellationToken);
        await using var session = new DesktopSessionFixture();
        var caster = session.Shell.Caster;

        await File.WriteAllTextAsync(session.Recordings, "Occupied", TestContext.Current.CancellationToken);
        await ExecuteAsync(caster.GoLiveCommand);
        caster.RecordingEnabled = true;
        await ExecuteAsync(caster.ToggleRecordingCommand);
        Assert.True(caster.HasRecordingError);
        Assert.False(caster.RecordingEnabled);
        Assert.True(session.Shell.CanStopSession);

        File.Delete(session.Recordings);
        caster.RecordingEnabled = true;
        await ExecuteAsync(caster.ToggleRecordingCommand);
        Assert.False(caster.HasRecordingError);
        Assert.True(caster.RecordingEnabled);
        var before = session.Audio.Returned;

        await session.WaitUntilAsync(() => session.Audio.Returned > before + 5);
        await ExecuteAsync(session.Shell.StopCommand);
        Assert.Single(Directory.GetFiles(session.Recordings, "*.openwave.json"));
    }
}
