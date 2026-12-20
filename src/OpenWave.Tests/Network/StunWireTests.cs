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

using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using OpenWave.Network.Nodes;
using OpenWave.Network.Transport;
using OpenWave.Protocol.Identity;
using Xunit;

namespace OpenWave.Tests.Network;

public sealed class StunWireTests
{
    [Fact]
    public void XorMappedAddressIsDecodedForMatchingTransaction()
    {
        var request = StunWire.CreateBindingRequest(out var transaction);

        Assert.Equal(20, request.Length);

        var response = CreateSuccessfulReply(request);

        Assert.True(StunWire.TryDecodeBindingResponse(response, transaction, out var mapped));
        Assert.Equal("203.0.113.10", mapped!.Address.ToString());
        Assert.Equal(43120, mapped.Port);
        transaction[0] ^= 1;
        Assert.False(StunWire.TryDecodeBindingResponse(response, transaction, out _));
    }

    // Fixed RFC 5389 / RFC 8489-compatible response vectors. FINGERPRINT values
    // were calculated independently using IEEE CRC32, not the parser under test.
    private const string FingerprintedSuccess =
        "010100142112A442000102030405060708090A0B0020000800018962EA12D54880280004CF111194";
    private const string FingerprintedWithSoftware =
        "010100202112A442000102030405060708090A0B0020000800018962EA12D548" +
        "8022000568656C6C6F000000802800043B9729EC";
    private const string BindingError420 =
        "011100082112A442000102030405060708090A0B0009000400000414";

    [Theory]
    [InlineData(FingerprintedSuccess)]
    [InlineData(FingerprintedWithSoftware)]
    public void ValidFingerprintAndOptionalAttributesAreAccepted(string encoded)
    {
        var response = Convert.FromHexString(encoded);
        var transaction = response.AsSpan(8, 12).ToArray();

        Assert.True(StunWire.TryDecodeBindingResponse(response, transaction, out var mapped));
        Assert.Equal(IPAddress.Parse("203.0.113.10"), mapped!.Address);
        Assert.Equal(43120, mapped.Port);
    }

    [Fact]
    public void CorruptedFingerprintIsRejected()
    {
        var response = Convert.FromHexString(FingerprintedSuccess);
        var transaction = response.AsSpan(8, 12).ToArray();

        response[28] ^= 1; // Alter the mapped IPv4 address without updating CRC.
        Assert.False(StunWire.TryDecodeBindingReply(response, transaction, out _));
        response = Convert.FromHexString(FingerprintedSuccess);
        response[^1] ^= 1; // Alter the CRC itself.
        Assert.False(StunWire.TryDecodeBindingReply(response, transaction, out _));
    }

    [Fact]
    public void FingerprintMustBeTheLastAttribute()
    {
        var response = Convert.FromHexString(FingerprintedSuccess);
        var transaction = response.AsSpan(8, 12).ToArray();

        Array.Resize(ref response, response.Length + 4);
        BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(2, 2),
            (ushort)(response.Length - 20));
        BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(response.Length - 4, 2), 0x8022);
        Assert.False(StunWire.TryDecodeBindingReply(response, transaction, out _));
    }

    [Fact]
    public void MalformedAttributeLengthsAreRejected()
    {
        var response = Convert.FromHexString(FingerprintedSuccess);
        var transaction = response.AsSpan(8, 12).ToArray();

        BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(22, 2), 9);
        Assert.False(StunWire.TryDecodeBindingReply(response, transaction, out _));
        response = Convert.FromHexString(FingerprintedSuccess);
        BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(2, 2), 16);
        Assert.False(StunWire.TryDecodeBindingReply(response, transaction, out _));
    }

    [Fact]
    public void BindingErrorIsRecognizedButNotTreatedAsMappedAddress()
    {
        var response = Convert.FromHexString(BindingError420);
        var transaction = response.AsSpan(8, 12).ToArray();

        Assert.True(StunWire.TryDecodeBindingReply(response, transaction, out var reply));
        Assert.Equal(420, reply.ErrorCode);
        Assert.Null(reply.MappedEndpoint);
        Assert.False(StunWire.TryDecodeBindingResponse(response, transaction, out _));

        response[26] = 2; // Invalid error class, outside 3xx–6xx.
        Assert.False(StunWire.TryDecodeBindingReply(response, transaction, out _));
    }

    [Fact]
    public void DifferentTransactionIsRejectedEvenWithValidFingerprint()
    {
        var response = Convert.FromHexString(FingerprintedSuccess);
        var transaction = response.AsSpan(8, 12).ToArray();

        transaction[0] ^= 0xff;
        Assert.False(StunWire.TryDecodeBindingReply(response, transaction, out _));
    }

    [Theory]
    [InlineData(23, 12)] // Attribute extends beyond the message.
    [InlineData(24, 1)]  // Nonzero reserved byte.
    [InlineData(25, 2)]  // Address family disagrees with the attribute length.
    [InlineData(21, 1)]  // No XOR-MAPPED-ADDRESS.
    public void MappingRequiresOneCompleteIpv4Attribute(int offset, byte value)
    {
        var request = StunWire.CreateBindingRequest(out var transaction);
        var response = CreateSuccessfulReply(request);

        response[offset] = value;
        Assert.False(StunWire.TryDecodeBindingReply(response, transaction, out _));
    }

    [Theory]
    [InlineData(FingerprintedSuccess)]
    [InlineData(BindingError420)]
    public void DuplicateAddressOrErrorCodeIsRejected(string encoded)
    {
        var message = Convert.FromHexString(encoded);
        var transaction = message.AsSpan(8, 12);
        var attribute = message.AsSpan(20, 4 + BinaryPrimitives.ReadUInt16BigEndian(message.AsSpan(22)));
        byte[] response = [.. message.AsSpan(0, 20), .. attribute, .. attribute];

        BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(2), (ushort)(2 * attribute.Length));
        Assert.False(StunWire.TryDecodeBindingReply(response, transaction, out _));
    }

    [Fact]
    public void BindingRepliesRequireAValidPortTransactionAndErrorCode()
    {
        var request = StunWire.CreateBindingRequest(out var transaction);

        Assert.False(StunWire.TryDecodeBindingResponse(CreateSuccessfulReply(request, port: 0), transaction, out _));
        Assert.False(StunWire.TryDecodeBindingReply(CreateSuccessfulReply(request), transaction.AsSpan(1), out _));

        var error = Convert.FromHexString(BindingError420);

        error[21] = 0;
        Assert.False(StunWire.TryDecodeBindingReply(error, error.AsSpan(8, 12), out _));
    }

    [Fact]
    public async Task ProbeRetransmitsTheSameTransactionWhenFirstDatagramIsLost()
    {
        using var identity = StationIdentity.Create();
        await using var node = new RadioNode(identity);
        using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));

        node.Start();

        var serverPort = ((IPEndPoint)server.Client.LocalEndPoint!).Port;
        var probe = node.ProbePublicEndpointAsync("127.0.0.1", serverPort, timeout.Token);

        var dropped = await server.ReceiveAsync(timeout.Token);
        var retried = await server.ReceiveAsync(timeout.Token);

        Assert.True(dropped.Buffer.AsSpan().SequenceEqual(retried.Buffer));

        var response = CreateSuccessfulReply(retried.Buffer);

        await server.SendAsync(response, retried.RemoteEndPoint, timeout.Token);

        var mapped = await probe;

        Assert.Equal(IPAddress.Parse("203.0.113.10"), mapped!.Address);
        Assert.Equal(43120, mapped.Port);
    }

    [Fact]
    public async Task ProbeReportsAStunErrorInsteadOfTimingOut()
    {
        using var identity = StationIdentity.Create();
        await using var node = new RadioNode(identity);
        using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));

        node.Start();

        var serverPort = ((IPEndPoint)server.Client.LocalEndPoint!).Port;
        var probe = node.ProbePublicEndpointAsync("127.0.0.1", serverPort, timeout.Token);

        var request = await server.ReceiveAsync(timeout.Token);
        var response = CreateErrorReply(request.Buffer);

        await server.SendAsync(response, request.RemoteEndPoint, timeout.Token);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await probe;
        });

        Assert.Contains("420", error.Message);
    }

    internal static byte[] CreateErrorReply(ReadOnlySpan<byte> request)
    {
        var response = Convert.FromHexString(BindingError420);

        request.Slice(8, 12).CopyTo(response.AsSpan(8, 12));

        return response;
    }

    internal static byte[] CreateSuccessfulReply(ReadOnlySpan<byte> request, string address = "203.0.113.10", int port = 43120)
    {
        var response = new byte[32];

        BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(0, 2), 0x0101);
        BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(2, 2), 12);
        request.Slice(4, 16).CopyTo(response.AsSpan(4, 16));
        BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(20, 2), 0x0020);
        BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(22, 2), 8);
        response[25] = 1;
        BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(26, 2), (ushort)(port ^ 0x2112));

        var publicIp = IPAddress.Parse(address).GetAddressBytes();

        for (var i = 0; i < 4; i++)
        {
            response[28 + i] = (byte)(publicIp[i] ^ request[4 + i]);
        }

        return response;
    }
}
