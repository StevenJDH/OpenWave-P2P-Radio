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

using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;

namespace OpenWave.Desktop.Infrastructure;

/// <summary>
/// Only the first desktop process serves URL activations. Other OpenWave P2P Radio processes are
/// still permitted, but launching a normal second instance does not forward or exit.
/// CurrentUserOnly confines the IPC endpoint to the user's account.
/// </summary>
internal sealed class UrlActivationBroker : IAsyncDisposable
{
    private static readonly string PipeName = CreatePipeName();
    private readonly CancellationTokenSource _stop = new();
    private readonly Action<string> _onInvite;
    private readonly Task _loop;
    private NamedPipeServerStream? _firstServer;

    private UrlActivationBroker(NamedPipeServerStream server, Action<string> onInvite)
    {
        _firstServer = server;
        _onInvite = onInvite;

        // The loop must dispose the first pipe even if shutdown precedes startup.
        _loop = Task.Run(() => ServeAsync(_stop.Token), CancellationToken.None);
    }

    public static UrlActivationBroker? TryStart(Action<string> onInvite)
    {
        try
        {
            return new UrlActivationBroker(CreateServer(), onInvite);
        }
        catch (IOException)
        {
            return null;
        } // Another OpenWave P2P Radio instance already serves deep links.
        catch (UnauthorizedAccessException)
        {
            return null;
        } // Do not attach to another user's pipe.
    }

    public static async Task<bool> TryForwardAsync(string url)
    {
        if (!UrlActivationArguments.TryParseUrl(url, out _))
        {
            return false;
        }

        // A short retry covers the interval between consecutive pipe-server connections.
        for (var attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

                await client.ConnectAsync(350);

                using var writer = new StreamWriter(client, new UTF8Encoding(false), bufferSize: 1024, leaveOpen: true)
                { AutoFlush = true };
                using var reader = new StreamReader(client, Encoding.UTF8, detectEncodingFromByteOrderMarks: false,
                    bufferSize: 1024, leaveOpen: true);

                await writer.WriteLineAsync(url);

                string? receipt = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(1));

                return receipt == "OK";
            }
            catch (Exception error) when (error is IOException or TimeoutException or
                OperationCanceledException or UnauthorizedAccessException)
            {
                if (attempt < 3)
                {
                    await Task.Delay(100);
                }
            }
        }

        return false;
    }

    private async Task ServeAsync(CancellationToken ct)
    {
        try
        {
            do
            {
                await using var server = Interlocked.Exchange(ref _firstServer, null) ?? CreateServer();
                await server.WaitForConnectionAsync(ct);

                using var reader = new StreamReader(server, Encoding.UTF8, detectEncodingFromByteOrderMarks: false,
                    bufferSize: 1024, leaveOpen: true);
                await using var writer = new StreamWriter(server, new UTF8Encoding(false),
                    bufferSize: 1024, leaveOpen: true)
                {
                    AutoFlush = true
                };

                string? url = await reader.ReadLineAsync(ct);

                if (UrlActivationArguments.TryParseUrl(url, out _))
                {
                    _onInvite(url!);
                    await writer.WriteLineAsync("OK".AsMemory(), ct);
                }
            }
            while (!ct.IsCancellationRequested);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Expected when closing the application and its activation pipe.
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
            ObjectDisposedException)
        {
            System.Diagnostics.Trace.TraceWarning($"OpenWave P2P Radio URL broker stopped: {error.Message}");
        }
    }

    private static NamedPipeServerStream CreateServer() => new(PipeName, PipeDirection.InOut, 1,
        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

    private static string CreatePipeName()
    {
        string identity = Environment.UserName + "|" +
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(identity));

        return DesktopApplicationMetadata.UrlPipePrefix + Convert.ToHexString(hash.AsSpan(0, 10));
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await _stop.CancelAsync().ConfigureAwait(false);
            await _loop.ConfigureAwait(false);
        }
        finally
        {
            _stop.Dispose();
        }
    }
}
