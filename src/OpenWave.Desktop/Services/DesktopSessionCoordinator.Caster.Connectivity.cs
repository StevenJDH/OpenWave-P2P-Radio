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


namespace OpenWave.Desktop.Services;

internal sealed partial class DesktopSessionCoordinator
{
    // These indicators are Caster-only and report independent STUN and reverse uplink states.
    private ConnectivityState _stunIndicatorState;
    private string _stunIndicatorDetail = string.Empty;
    private string _stunIndicatorTooltip = string.Empty;
    private ConnectivityState _reverseUplinkIndicatorState;
    private string _reverseUplinkIndicatorDetail = string.Empty;
    private string _reverseUplinkIndicatorTooltip = string.Empty;
    private string? _reverseUplinkTarget;
    private bool _reverseUplinkWasConnected;

    private void SetStunIndicator(ConnectivityState state, string detail, string tooltip)
    {
        _stunIndicatorState = state;
        _stunIndicatorDetail = detail;
        _stunIndicatorTooltip = tooltip;
        UpdateCasterConnectivityIndicators();
    }

    private void SetReverseUplinkIndicator(ConnectivityState state, string detail, string tooltip)
    {
        if (_reverseUplinkIndicatorState == state && _reverseUplinkIndicatorDetail == detail &&
            _reverseUplinkIndicatorTooltip == tooltip)
        {
            return;
        }

        _reverseUplinkIndicatorState = state;
        _reverseUplinkIndicatorDetail = detail;
        _reverseUplinkIndicatorTooltip = tooltip;
        UpdateCasterConnectivityIndicators();
    }

    private void RefreshCasterUplinkIndicator()
    {
        if (_reverseUplinkTarget is null || _node is not { IsCaster: true })
        {
            return;
        }

        var connected = _node.ReverseUplinkConnected;

        if (connected)
        {
            _reverseUplinkWasConnected = true;
        }

        var (state, detail, description) = (connected, _reverseUplinkWasConnected) switch
        {
            (true, _) => (ConnectivityState.Success, "Relay connected",
                "Authenticated reverse uplink established."),
            (false, true) => (ConnectivityState.Pending, "Reconnecting",
                "Connection lost. Retrying authentication."),
            _ => (ConnectivityState.Pending, "Connecting to relay",
                "Waiting for the authenticated reverse uplink handshake.")
        };

        SetReverseUplinkIndicator(state, detail, $"Relay: {_reverseUplinkTarget}\n{description}");
    }

    private void ResetCasterConnectivityIndicators()
    {
        _stunIndicatorState = ConnectivityState.Hidden;
        _stunIndicatorDetail = string.Empty;
        _stunIndicatorTooltip = string.Empty;
        _reverseUplinkIndicatorState = ConnectivityState.Hidden;
        _reverseUplinkIndicatorDetail = string.Empty;
        _reverseUplinkIndicatorTooltip = string.Empty;
        _reverseUplinkTarget = null;
        _reverseUplinkWasConnected = false;
        UpdateCasterConnectivityIndicators();
    }

    private void UpdateCasterConnectivityIndicators()
    {
        var showStun = _stunIndicatorState != ConnectivityState.Hidden;
        var showReverseUplink = _reverseUplinkIndicatorState != ConnectivityState.Hidden;

        _viewModel.ShowCasterConnectivityIndicators = showStun || showReverseUplink;
        _viewModel.ShowStunIndicator = showStun;
        _viewModel.ShowReverseUplinkIndicator = showReverseUplink;
        _viewModel.ShowCasterConnectivitySeparator = showStun || showReverseUplink;

        if (showStun)
        {
            _viewModel.StunIndicatorDetailText = _stunIndicatorDetail;
            _host.SetConnectivityIndicator(true, _stunIndicatorTooltip, _stunIndicatorState);
        }

        if (showReverseUplink)
        {
            _viewModel.ReverseUplinkIndicatorDetailText = _reverseUplinkIndicatorDetail;
            _host.SetConnectivityIndicator(false, _reverseUplinkIndicatorTooltip, _reverseUplinkIndicatorState);
        }
    }
}
