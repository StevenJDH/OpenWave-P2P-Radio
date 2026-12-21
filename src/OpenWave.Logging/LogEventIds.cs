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

namespace OpenWave.Logging;

/// <summary>
/// Stable identifiers shared by headless applications that report the same operation.
/// </summary>
public static class LogEventIds
{
    public const int Startup = 1;
    public const int Ready = 2;
    public const int Shutdown = 3;

    public const int Information = 100;
    public const int Field = 101;
    public const int Debug = 202;
    public const int Warning = 203;
    public const int Error = 204;

    public const int ChallengeIssued = 102;
    public const int RegistrationCreated = 103;
    public const int RegistrationRefreshed = 104;
    public const int RegistrationWithdrawn = 105;
    public const int RegistrationExpired = 106;
    public const int DirectoryQueried = 107;
    public const int RequestRejected = 108;
    public const int RequestCompleted = 109;
    public const int RequestFailed = 110;
    public const int IdentityDetail = 111;
    public const int ServerError = 112;

    public const int UpstreamConnected = 207;
    public const int UpstreamLost = 208;
    public const int AudioReceived = 209;
    public const int Status = 210;

    public const int Station = 301;
    public const int Network = 302;
    public const int Playlist = 303;
    public const int Track = 304;
    public const int Standby = 305;
    public const int StationInvite = 306;
    public const int UpdatedStationInvite = 307;
    public const int StunMapping = 308;
}
