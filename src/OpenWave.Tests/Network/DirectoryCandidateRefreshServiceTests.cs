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
using System.Net.Http.Json;
using OpenWave.Network.Directory;
using OpenWave.Network.Nodes;
using OpenWave.Protocol.Identity;
using Xunit;

namespace OpenWave.Tests.Network;

public sealed class DirectoryCandidateRefreshServiceTests
{
    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task InitialLookupIsNotRepeatedWhenWorkerStarts(HttpStatusCode status)
    {
        using var origin = StationIdentity.Create();
        var invite = origin.CreateInvite("127.0.0.1", 43120);
        await using var node = new RadioNode(invite);
        using var handler = new QueryHandler(status);
        using var http = new HttpClient(handler);
        var warnings = new List<string>();
        var service = new DirectoryCandidateRefreshService(node,
            new DirectoryClient(http, new Uri("http://localhost")), invite, (heading, detail) => warnings.Add($"{heading}{detail}"));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        await service.RefreshInitialAsync(stop.Token);
        Assert.Equal(1, handler.Queries);
        Assert.Contains("station=" + origin.Fingerprint, handler.LastQuery, StringComparison.Ordinal);
        Assert.Equal(status == HttpStatusCode.OK ? 0 : 1, warnings.Count);

        var worker = service.RunAsync(stop.Token);

        try
        {
            Assert.Equal(1, handler.Queries);
        }
        finally
        {
            stop.Cancel();
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => worker);
        Assert.Equal(1, handler.Queries);
    }

    [Fact]
    public async Task SessionCancellationInterruptsAnActiveLookupWithoutReportingFailure()
    {
        using var origin = StationIdentity.Create();
        var invite = origin.CreateInvite("127.0.0.1", 43120);
        await using var node = new RadioNode(invite);
        using var handler = new BlockingQueryHandler();
        using var http = new HttpClient(handler);
        var warnings = new List<string>();
        var service = new DirectoryCandidateRefreshService(node,
            new DirectoryClient(http, new Uri("http://localhost")), invite, (heading, detail) => warnings.Add($"{heading}{detail}"));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var worker = service.RunAsync(stop.Token);

        try
        {
            await handler.Started.Task.WaitAsync(stop.Token);
        }
        finally
        {
            stop.Cancel();
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => worker);
        Assert.Empty(warnings);
    }

    private sealed class BlockingQueryHandler : HttpMessageHandler
    {
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Started.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);

            throw new InvalidOperationException("The lookup must be canceled.");
        }
    }

    private sealed class QueryHandler(HttpStatusCode status) : HttpMessageHandler
    {
        internal int Queries { get; private set; }
        internal string LastQuery { get; private set; } = string.Empty;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("/stations", request.RequestUri!.AbsolutePath);
            LastQuery = request.RequestUri.Query;
            Assert.Contains("sample=true", LastQuery, StringComparison.Ordinal);
            Assert.Contains($"limit={RadioNodeLimits.MaximumUpstreamCandidates}", LastQuery, StringComparison.Ordinal);
            Queries++;

            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = JsonContent.Create(new DirectoryPage([], null), NetworkJsonContext.Default.DirectoryPage)
            });
        }
    }
}
