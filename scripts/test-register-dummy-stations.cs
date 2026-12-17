#!/usr/bin/env -S dotnet --
#:sdk Microsoft.NET.Sdk
#:property TargetFramework=net10.0
#:property PublishAot=false
#:property IsAotCompatible=false
#:project ../src/OpenWave.Network/OpenWave.Network.csproj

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
using OpenWave.Network.Directory;
using OpenWave.Network.Discovery;
using OpenWave.Protocol.Identity;

// Run from the repository root: dotnet run scripts/test-register-dummy-stations.cs [directory URL]
// Default: http://127.0.0.1:5000. Use a disposable local Discovery instance.
// Announcements are for UI testing only. They do not broadcast audio.
var directoryText = args.Length > 0 ? args[0] : "http://127.0.0.1:5000";

if (!Uri.TryCreate(directoryText, UriKind.Absolute, out var directory) ||
    (directory.Scheme != Uri.UriSchemeHttps &&
     !(directory.Scheme == Uri.UriSchemeHttp && directory.IsLoopback)))
{
    Console.Error.WriteLine("Specify an HTTPS directory URL, or HTTP on localhost.");
    Environment.ExitCode = 1;

    return;
}

string[] names =
[
    "Test Ambient Waves", "Test Blues Station", "Test Classical Radio",
    "Test Country Roads", "Test Dance Floor", "Test Deep House",
    "Test Electronic Beats", "Test Folk Music", "Test Funk Radio",
    "Test Indie Waves", "Test Jazz After Dark", "Test Jazz Classics",
    "Test Jazz Fusion", "Test Latin Rhythms", "Test Lo-Fi Lounge",
    "Test Metal Station", "Test Morning Talk", "Test News Radio",
    "Test Oldies Gold", "Test Pop Hits", "Test Punk Rock",
    "Test Reggae Vibes", "Test Retro FM", "Test Rock Radio",
    "Test Soul Sessions", "Test Synthwave Nights", "Test World Music"
];

using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
var healthUri = new Uri(directory, "/health");
var stationsUri = new Uri(directory, "/stations");
var client = new DirectoryClient(http, directory);

try
{
    using var health = await http.GetAsync(healthUri);

    health.EnsureSuccessStatusCode();
}
catch (Exception error) when (error is HttpRequestException or OperationCanceledException)
{
    Console.Error.WriteLine($"Cannot reach Discovery at {directory}: {error.Message}");
    Environment.ExitCode = 1;

    return;
}

Console.WriteLine($"Registering {names.Length} temporary test stations at {stationsUri}\n");
var accepted = 0;

for (var index = 0; index < names.Length; index++)
{
    using var identity = StationIdentity.Create();
    using var publisher = new DirectoryPublisher(client, identity);
    // Dummy stations have no audio session, but their names still require origin proof.
    var revision = (ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() << 16;
    var station = new StationAnnouncement(identity.StationId, names[index], "127.0.0.1", 43120,
        identity.PublicKey, index % 4 == 0, "caster")
    {
        Descriptor = StationDescriptor.Sign(identity, names[index], revision)
    };

    try
    {
        // Use the real challenge-response protocol, including the shared client's bounded retry.
        await publisher.PublishAsync(station, () => true, CancellationToken.None);
    }
    catch (Exception error) when (error is HttpRequestException or OperationCanceledException)
    {
        Console.Error.WriteLine($"\nRegistration {index + 1} failed: {error.Message}");

        if (error is HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests })
        {
            Console.Error.WriteLine("A directory admission limit was reached. Check the configured limits and retry later.");
        }

        Environment.ExitCode = 1;
        break;
    }

    accepted++;
    Console.WriteLine($"{accepted,2}/{names.Length}: {station.Name}");
}

Console.WriteLine($"\nRegistered {accepted} of {names.Length} stations.\n");
Console.WriteLine("In Desktop > Discover, use Browse directory with the same URL.");
Console.WriteLine("With 25 per page, 27 stations should give two pages.");
// Intentionally do not withdraw or refresh: the listings must remain available for UI testing.
Console.WriteLine("These listings expire about 42 seconds after registration. Browse promptly.");
Console.WriteLine("This script does not start audio streams or permanently save test identities.");
