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

using OpenWave.Desktop.Infrastructure;
using OpenWave.Desktop.Services;
using OpenWave.Protocol.Identity;
using Xunit;
using static OpenWave.Tests.Desktop.DesktopSessionFixture;

namespace OpenWave.Tests.Desktop;

public sealed class DesktopInvitationTests
{
    [Fact]
    public async Task AStartupInvitationTunesOnlyAfterTheWindowOpensAndLaterLinksRequireAChoice()
    {
        await using var origin = new DesktopSessionFixture();
        await using var session = new DesktopSessionFixture();

        await ExecuteAsync(origin.Shell.Caster.GoLiveCommand);
        string invitation = origin.Shell.Station.Invitation!;

        session.ReceiveUrl("https://example.org");
        session.ReceiveUrl(invitation);
        Assert.Equal(0, session.Activations);
        session.Open();
        await session.WaitUntilAsync(() => session.Audio.Audible > 0);
        Assert.Null(session.OfferedCurrentWindow);
        Assert.Equal(invitation, session.Shell.Tuner.Invitation);

        await ExecuteAsync(session.Shell.StopCommand);
        session.ReceiveUrl(invitation);
        Assert.True(session.OfferedCurrentWindow);
        Assert.False(session.Shell.CanStopSession);
        session.LinkChoice = LinkAction.Current;
        session.ReceiveUrl(invitation);
        await session.WaitUntilAsync(() => session.Shell.ModeBadgeText == "CONNECTED · PLAYING");
        Assert.Equal(3, session.Activations);
        await session.CloseAsync();
        session.ReceiveUrl(invitation);
        Assert.Equal(3, session.Activations);
    }

    [Fact]
    public async Task ProtocolActivationCannotReplaceABroadcastButCanOpenANewInstance()
    {
        await using var session = new DesktopSessionFixture();
        using var remote = StationIdentity.Create();
        string invitation = remote.CreateInvite("127.0.0.1", 43120).ToUri().ToString();

        session.Open();
        await ExecuteAsync(session.Shell.Caster.GoLiveCommand);
        session.LinkChoice = LinkAction.Current;
        session.ReceiveUrl(invitation);
        Assert.False(session.OfferedCurrentWindow);
        Assert.Contains(session.Notifications, notification => notification.Title == "Caster active");
        Assert.Null(session.LaunchedInvitation);
        session.LinkChoice = LinkAction.New;
        session.ReceiveUrl(invitation);
        Assert.Equal(invitation, session.LaunchedInvitation);
        Assert.Contains("LIVE", session.Shell.PlayingMode);
    }

    [Fact]
    public void HandlerLaunchPreservesTheInvitationAsASingleArgumentWithoutAShell()
    {
        using var station = StationIdentity.Create();
        string invitation = station.CreateInvite("127.0.0.1", 43120).ToUri().ToString();
        var launch = UrlHandlerProcess.CreateLaunch(invitation);
        var entry = UrlHandlerProcess.CreateLaunchForDesktopEntry();

        Assert.False(launch.UseShellExecute);
        Assert.Equal(entry, new[] { launch.FileName }.Concat(launch.ArgumentList.SkipLast(2)));
        Assert.Equal(UrlActivationArguments.NewInstanceOption, launch.ArgumentList[^2]);
        Assert.Equal(invitation, launch.ArgumentList[^1]);
        string expected = string.Join(" ", entry.Select(argument => $"\"{argument}\""));

        Assert.Equal($"{expected} \"%1\"", UrlHandlerProcess.WindowsCommand());
        Assert.Throws<ArgumentException>(() => UrlHandlerProcess.CreateLaunch("openwave://join/invalid"));
    }
}
