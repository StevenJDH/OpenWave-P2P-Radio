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
using OpenWave.Caster.Configuration;
using OpenWave.Caster.Infrastructure.Logging;
using OpenWave.Network.Directory;
using OpenWave.Network.Discovery;
using OpenWave.Network.Nodes;
using OpenWave.Protocol.Identity;

namespace OpenWave.Caster.Services;

/// <summary>
/// Independent LAN, direct directory and optional STUN publication for an origin.
/// </summary>
internal sealed class CasterConnectivity(CasterStartupOptions options, RadioNode node,
    StationAnnouncement fallback, CasterLog log)
{
    private readonly StationAnnouncement _fallback = fallback;
    private StationAnnouncement _advertisement = fallback;

    internal StationAnnouncement CurrentAdvertisement => Volatile.Read(ref _advertisement);

    internal Task InitializeStunAsync(string host, CancellationToken ct)
        => RefreshStunAsync(host, reportChange: false, ct);

    internal async Task RunLanAsync(LanAdvertiser advertise, CancellationToken ct)
    {
        // LAN discovery uses the sender address and the actual local listening port,
        // never the public NAT mapping selected for direct internet invitations.
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await advertise(() => _fallback with
                {
                    Port = node.Port,
                    AvailableSlots = node.AvailableDownstreamSlots
                }, ct);
            }
            catch (SocketException error)
            {
                log.NetworkWarning("LAN advertisement unavailable", $": {error.Message}. Retrying.");
                await Task.Delay(TimeSpan.FromSeconds(5), ct);
            }
        }
    }

    internal async Task RunReferralDiscoveryAsync(Uri uri, CancellationToken ct)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        var candidates = new DirectoryCandidateRefreshService(node, new DirectoryClient(http, uri),
            _fallback.ToInvite(), log.DirectoryWarning, log.Diagnostic);

        await candidates.RunAsync(ct);
    }

    internal async Task RunDirectoryAsync(StationIdentity identity, Uri uri, CancellationToken ct)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        using var publisher = new DirectoryPublisher(new DirectoryClient(http, uri), identity);
        using var timer = new PeriodicTimer(RelayAdvertisementService.RegistrationInterval);

        bool? published = null;

        try
        {
            do
            {
                published = await RefreshDirectoryAsync(publisher, uri, published, ct);
            }
            while (await timer.WaitForNextTickAsync(ct));
        }
        finally
        {
            await publisher.WithdrawBestEffortAsync(error => log.DirectoryWarning(error.Message));
        }
    }

    private async Task<bool?> RefreshDirectoryAsync(
        DirectoryPublisher publisher,
        Uri uri,
        bool? published,
        CancellationToken ct)
    {
        try
        {
            var station = CurrentAdvertisement with { AvailableSlots = node.AvailableDownstreamSlots };

            if (!await DirectoryRegistrationPolicy.CanPublishAsync(station.Host, uri, ct))
            {
                await publisher.WithdrawBestEffortAsync(error => log.DirectoryWarning(error.Message));

                if (published != false)
                {
                    log.DirectoryWarning("Direct registration skipped", ": endpoint is not public. Use a public endpoint or local directory. Relay registration is independent.");
                }

                return false;
            }

            if (await publisher.PublishAsync(station, () => !ct.IsCancellationRequested, ct) && published != true)
            {
                log.Directory("Registered direct endpoint", $" {station.Host}:{station.Port}, with a refresh every 12 seconds.");
            }

            return true;
        }
        catch (Exception error) when (error is HttpRequestException or IOException)
        {
            log.DirectoryWarning("Registration unavailable", $": {error.Message}. Retrying.");

            return null;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            log.DirectoryWarning("Directory request timed out", ". Retrying.");

            return null;
        }
    }

    internal async Task RunStunAsync(string host, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));

        while (await timer.WaitForNextTickAsync(ct))
        {
            await RefreshStunAsync(host, reportChange: true, ct);
        }
    }

    private async Task RefreshStunAsync(string host, bool reportChange, CancellationToken ct)
    {
        IPEndPoint? mapping = null;

        try
        {
            mapping = await node.ProbePublicEndpointAsync(host, options.StunPort, ct);

            if (mapping is null)
            {
                log.NetworkWarning("STUN mapping unavailable", ". Using the configured endpoint.");
            }
            else
            {
                log.Diagnostic("Observed STUN mapping", $": {mapping}, but direct reachability is not verified.");
            }
        }
        catch (Exception error) when (error is SocketException or TimeoutException or ArgumentException or InvalidOperationException)
        {
            log.NetworkWarning("STUN probe unavailable", $": {error.Message}. Using the configured endpoint.");
        }

        var next = options.AdvertiseStun && mapping is not null &&
            mapping.Address.AddressFamily == AddressFamily.InterNetwork && DirectoryRegistrationPolicy.IsPublicAddress(mapping.Address)
            ? _fallback with { Host = mapping.Address.ToString(), Port = mapping.Port } : _fallback;
        var prior = Interlocked.Exchange(ref _advertisement, next);

        if (reportChange && (prior.Host != next.Host || prior.Port != next.Port))
        {
            log.Station("Updated station invite", $": {next.ToInvite().ToUri()}");
        }
    }
}
