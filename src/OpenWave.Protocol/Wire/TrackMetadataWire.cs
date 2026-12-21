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


// Ignore Spelling: Datagram

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using OpenWave.Protocol.Identity;

namespace OpenWave.Protocol.Wire;

/// <summary>
/// Origin-authenticated, per-track information that never includes local file paths.
/// </summary>
public readonly record struct TrackMetadataFrame(Guid StationId, ulong SessionEpoch,
    uint Sequence, string Title, string? Artist, string? Album = null, bool IsStandby = false);

/// <summary>
/// Separately signed track information. The station key, session epoch and metadata
/// sequence bind titles to the same origin as audio without enlarging every Opus frame.
/// </summary>
public static class TrackMetadataWire
{
    public const string StandbyTitle = "Waiting for audio";
    public const int MaxTitleBytes = 160;
    public const int MaxArtistBytes = 120;
    public const int MaxAlbumBytes = 120;
    public const int HeaderSize = 102;
    public const int MaxDatagram = HeaderSize + MaxTitleBytes + MaxArtistBytes + MaxAlbumBytes;
    private const int SignedPrefixSize = 38;
    private const byte WireVersion = 1;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static bool LooksLike(ReadOnlySpan<byte> packet)
        => packet.Length >= 2 && packet[0] == 'O' && packet[1] == 'M';

    /// <summary>
    /// Remove controls and truncate at a UTF-8 code point boundary.
    /// </summary>
    public static string SanitizeText(string? value, int maximumBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumBytes);

        var result = new StringBuilder();
        var used = 0;

        foreach (var rune in (value ?? string.Empty).Trim().EnumerateRunes())
        {
            if (Rune.IsControl(rune))
            {
                continue;
            }

            if (used + rune.Utf8SequenceLength > maximumBytes)
            {
                break;
            }

            result.Append(rune.ToString());
            used += rune.Utf8SequenceLength;
        }

        return result.ToString().Trim();
    }

    public static byte[] Encode(StationIdentity signer, ulong sessionEpoch,
        uint sequence, string title, string? artist = null, string? album = null, bool isStandby = false)
    {
        if (sessionEpoch == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sessionEpoch));
        }

        if (sequence == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sequence));
        }

        if (isStandby)
        {
            title = StandbyTitle;
            artist = null;
            album = null;
        }

        title = SanitizeText(title, MaxTitleBytes);
        artist = SanitizeText(artist, MaxArtistBytes);
        album = SanitizeText(album, MaxAlbumBytes);

        if (title.Length == 0)
        {
            throw new ArgumentException("A track title is required.", nameof(title));
        }

        var titleBytes = StrictUtf8.GetBytes(title);
        var artistBytes = StrictUtf8.GetBytes(artist);
        var albumBytes = StrictUtf8.GetBytes(album);
        var packet = new byte[HeaderSize + titleBytes.Length + artistBytes.Length + albumBytes.Length];

        packet[0] = (byte)'O';
        packet[1] = (byte)'M';
        packet[2] = WireVersion;
        packet[3] = isStandby ? (byte)2 : (byte)1;
        signer.StationId.TryWriteBytes(packet.AsSpan(4, 16));
        BinaryPrimitives.WriteUInt64BigEndian(packet.AsSpan(20, 8), sessionEpoch);
        BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(28, 4), sequence);
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(32, 2), (ushort)titleBytes.Length);
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(34, 2), (ushort)artistBytes.Length);
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(36, 2), (ushort)albumBytes.Length);
        titleBytes.CopyTo(packet.AsSpan(HeaderSize));
        artistBytes.CopyTo(packet.AsSpan(HeaderSize + titleBytes.Length));
        albumBytes.CopyTo(packet.AsSpan(HeaderSize + titleBytes.Length + artistBytes.Length));
        OriginPacketSignature.Sign(signer, packet, SignedPrefixSize);

        return packet;
    }

    /// <summary>
    /// Untrusted framing check. Callers must verify before using any field.
    /// </summary>
    public static bool TryReadPrefix(ReadOnlySpan<byte> packet,
        out Guid stationId, out ulong epoch, out uint sequence)
    {
        stationId = Guid.Empty;
        epoch = 0;
        sequence = 0;

        if ((packet.Length < HeaderSize + 1 || packet.Length > MaxDatagram) ||
            !LooksLike(packet) || packet[2] != WireVersion || packet[3] is not (1 or 2))
        {
            return false;
        }

        var titleLength = BinaryPrimitives.ReadUInt16BigEndian(packet.Slice(32, 2));
        var artistLength = BinaryPrimitives.ReadUInt16BigEndian(packet.Slice(34, 2));
        var albumLength = BinaryPrimitives.ReadUInt16BigEndian(packet.Slice(36, 2));

        if (titleLength is 0 or > MaxTitleBytes || artistLength > MaxArtistBytes ||
            albumLength > MaxAlbumBytes ||
            (packet[3] == 2 && (artistLength != 0 || albumLength != 0)) ||
            packet.Length != HeaderSize + titleLength + artistLength + albumLength)
        {
            return false;
        }

        epoch = BinaryPrimitives.ReadUInt64BigEndian(packet.Slice(20, 8));
        sequence = BinaryPrimitives.ReadUInt32BigEndian(packet.Slice(28, 4));

        if (epoch == 0 || sequence == 0)
        {
            return false;
        }

        stationId = new Guid(packet.Slice(4, 16));

        return true;
    }

    public static bool TryDecode(ReadOnlySpan<byte> packet, ECDsa verifier,
        out TrackMetadataFrame metadata)
    {
        metadata = default;

        if (!TryReadPrefix(packet, out var stationId, out var epoch, out var sequence) ||
            !OriginPacketSignature.Verify(packet, verifier, SignedPrefixSize))
        {
            return false;
        }

        try
        {
            var titleLength = BinaryPrimitives.ReadUInt16BigEndian(packet.Slice(32, 2));
            var artistLength = BinaryPrimitives.ReadUInt16BigEndian(packet.Slice(34, 2));
            var albumLength = BinaryPrimitives.ReadUInt16BigEndian(packet.Slice(36, 2));
            string title = StrictUtf8.GetString(packet.Slice(HeaderSize, titleLength));
            string artist = StrictUtf8.GetString(packet.Slice(HeaderSize + titleLength, artistLength));
            string album = StrictUtf8.GetString(packet.Slice(HeaderSize + titleLength + artistLength, albumLength));

            if (title != SanitizeText(title, MaxTitleBytes) ||
                artist != SanitizeText(artist, MaxArtistBytes) ||
                album != SanitizeText(album, MaxAlbumBytes))
            {
                return false;
            }

            if (packet[3] == 2 && title != StandbyTitle)
            {
                return false;
            }

            metadata = new TrackMetadataFrame(stationId, epoch, sequence, title,
                artist.Length == 0 ? null : artist, album.Length == 0 ? null : album, packet[3] == 2);

            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }
}
