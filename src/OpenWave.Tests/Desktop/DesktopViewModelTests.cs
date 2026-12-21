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
using OpenWave.Desktop.ViewModels;
using Xunit;

namespace OpenWave.Tests.Desktop;

public sealed class DesktopViewModelTests
{
    [Fact]
    public void NavigationKeepsOneWorkspaceVisibleAndNotifiesChanges()
    {
        var shell = new MainWindowViewModel(_ => Task.CompletedTask);
        var tunerChanges = 0;
        shell.Tuner.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WorkspaceViewModel.IsVisible))
            {
                tunerChanges++;
            }
        };

        Assert.True(shell.Station.IsVisible);
        Assert.False(shell.Tuner.IsVisible);

        shell.Select(shell.Tuner);
        Assert.False(shell.Station.IsVisible);
        Assert.True(shell.Tuner.IsVisible);
        Assert.Equal(1, tunerChanges);

        shell.Select(shell.Discover);
        Assert.False(shell.Tuner.IsVisible);
        Assert.True(shell.Discover.IsVisible);
        Assert.Equal(2, tunerChanges);

        shell.Select(shell.Discover);
        Assert.True(shell.Discover.IsVisible);
        Assert.Equal(2, tunerChanges);
    }

    [Theory]
    [InlineData(false, false, false, true)]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, false, false)]
    [InlineData(true, true, false, false)]
    [InlineData(false, true, true, true)]
    [InlineData(true, true, true, false)]
    public void CasterMenuRespectsBothPortAndSessionRestrictions(
        bool portUnavailable, bool sessionLocked, bool casterSession, bool expected)
        => Assert.Equal(expected, DesktopSessionCoordinator.CanOpenCaster(
            portUnavailable, sessionLocked, casterSession));

    [Fact]
    public void NavigationHintNotifiesOnlyOnRealChanges()
    {
        var shell = new MainWindowViewModel(_ => Task.CompletedTask);
        var changes = 0;
        shell.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.IsNavigationHintVisible))
            {
                changes++;
            }
        };

        shell.IsNavigationHintVisible = true;
        shell.IsNavigationHintVisible = true;
        shell.IsNavigationHintVisible = false;
        Assert.Equal(2, changes);
    }

    [Theory]
    [InlineData("https://example.com", true)]
    [InlineData("http://example.com", false)]
    [InlineData("http://127.0.0.1:8080", false)]
    [InlineData("openwave://join/test", false)]
    [InlineData("not-a-url", false)]
    public void AboutLinksRequireAbsoluteHttpsUrls(string value, bool expected)
        => Assert.Equal(expected, AboutViewModel.IsHttpsUrl(value));

    [Fact]
    public void AsyncCommandExecutesOnceWhenEnabled()
    {
        var calls = 0;
        var command = new AsyncRelayCommand(() =>
        {
            calls++;

            return Task.CompletedTask;
        });

        Assert.True(command.CanExecute(null));
        command.Execute(null);
        Assert.Equal(1, calls);
        Assert.True(command.CanExecute(null));
    }

    [Fact]
    public void AboutCommandsRemainDisabledUntilInitialized()
    {
        var launched = false;
        var about = new AboutViewModel(_ =>
        {
            launched = true;

            return Task.CompletedTask;
        });

        Assert.False(about.OpenRepositoryCommand.CanExecute(null));
        Assert.False(about.OpenDonateCommand.CanExecute(null));
        Assert.False(about.OpenSponsorCommand.CanExecute(null));
        Assert.False(about.OpenThirdPartyNoticesCommand.CanExecute(null));
        about.OpenRepositoryCommand.Execute(null);
        Assert.False(launched);
    }

    [Fact]
    public void WorkspaceInputsNotifyAndPersistAcrossNavigation()
    {
        var shell = new MainWindowViewModel(_ => Task.CompletedTask);
        var changed = new List<string?>();

        shell.Station.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        shell.Station.StationName = "Example Radio";
        shell.Station.StationName = "Example Radio";
        shell.Select(shell.Tuner);
        shell.Select(shell.Station);
        Assert.Equal("Example Radio", shell.Station.StationName);
        Assert.Single(changed, name => name == nameof(StationViewModel.StationName));
    }

    [Fact]
    public void ProgrammaticRecordingChangesDoNotExecuteTheToggleCommand()
    {
        var shell = new MainWindowViewModel(_ => Task.CompletedTask);
        var calls = 0;

        shell.Caster.ToggleRecordingCommand = new RelayCommand(() => calls++);
        shell.Caster.RecordingEnabled = true;
        shell.Caster.RecordingEnabled = false;
        Assert.Equal(0, calls);
        shell.Caster.ToggleRecordingCommand.Execute(null);
        Assert.Equal(1, calls);
    }

    [Fact]
    public void RelayCommandIsUnavailableUntilComposed()
    {
        Assert.False(RelayCommand.Unavailable.CanExecute(null));
        RelayCommand.Unavailable.Execute(null);
    }

    [Fact]
    public void ParameterizedAsyncCommandForwardsTheSelectedRow()
    {
        var row = new object();

        object? received = null;
        var command = new AsyncRelayCommand(parameter =>
        {
            received = parameter;

            return Task.CompletedTask;
        });

        command.Execute(row);
        Assert.Same(row, received);
    }

    [Fact]
    public async Task SettingsRefreshAndRegistrationPublishStateWithoutAWindow()
    {
        var state = UrlHandlerState.NotRegistered;
        var notifications = new List<bool>();
        var settings = new SettingsViewModel();

        settings.Configure(() => new(state), _ => state = UrlHandlerState.Current, _ => state = UrlHandlerState.NotRegistered,
            () => false, (_, _, success) => notifications.Add(success));
        await settings.RefreshAsync();
        Assert.True(settings.ShowDisabledIcon);
        Assert.True(settings.CanRegister);
        await settings.ChangeAsync(true);
        Assert.True(settings.ShowRegisteredIcon);
        Assert.False(settings.ShowDisabledIcon);
        Assert.True(settings.CanUnregister);
        await settings.ChangeAsync(false);
        Assert.True(settings.ShowDisabledIcon);
        Assert.Equal(new[] { true, true }, notifications);
    }
}
