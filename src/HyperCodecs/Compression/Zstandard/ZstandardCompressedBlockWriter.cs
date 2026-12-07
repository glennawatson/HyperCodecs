// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Compression.Zstandard;

/// <summary>Writes a compressed candidate containing verbatim literals and finite-state-coded matches.</summary>
internal static class ZstandardCompressedBlockWriter
{
    /// <summary>The first literal count that requires a two-byte header.</summary>
    private const int MediumLiteralCount = 32;

    /// <summary>The first literal count that requires a three-byte header.</summary>
    private const int LargeLiteralCount = 4096;

    /// <summary>The first sequence count that needs two bytes.</summary>
    private const int MediumSequenceCount = 128;

    /// <summary>The first sequence count that needs three bytes.</summary>
    private const int LargeSequenceCount = 0x7F00;

    /// <summary>The aligned storage for a three-byte compressed header.</summary>
    private const int ThreeBytes = 3;

    /// <summary>The number of bits in a single encoded byte.</summary>
    private const int ByteBits = 8;

    /// <summary>Attempts to encode a block in fewer bytes than its raw representation.</summary>
    /// <param name="source">The uncompressed block.</param>
    /// <param name="hash">The reusable match-finding slots.</param>
    /// <param name="matches">Storage for every possible match.</param>
    /// <param name="destination">A candidate buffer smaller than the raw block.</param>
    /// <param name="token">Cancels match finding and encoding.</param>
    /// <returns>The compressed block size, or zero if it would not be smaller.</returns>
    internal static int Write(ReadOnlySpan<byte> source, Span<int> hash, Span<ZstandardEncodeMatch> matches, Span<byte> destination, CancellationToken token)
    {
        var count = ZstandardMatchFinder.Find(source, hash, matches, out var literalCount, token);
        if (count == 0)
        {
            return 0;
        }

        var literalHeader = GetLiteralHeaderLength(literalCount);
        var sequenceHeader = GetSequenceHeaderLength(count);
        var sequenceOffset = literalHeader + literalCount;
        var bitstreamOffset = sequenceOffset + sequenceHeader;
        if (bitstreamOffset >= destination.Length)
        {
            return 0;
        }

        var blockMatches = matches[..count];
        var written = ZstandardSequenceEncoder.Write(blockMatches, destination[bitstreamOffset..], token);
        if (written == 0)
        {
            return 0;
        }

        WriteLiteralHeader(destination, literalCount, literalHeader);
        WriteLiterals(source, blockMatches, destination[literalHeader..sequenceOffset]);
        WriteSequenceHeader(destination.Slice(sequenceOffset, sequenceHeader), count);
        return bitstreamOffset + written;
    }

    /// <summary>Gets the required width of a raw literal section header.</summary>
    /// <param name="count">The number of raw literals.</param>
    /// <returns>The header length in bytes.</returns>
    private static int GetLiteralHeaderLength(int count) => count switch
    {
        < MediumLiteralCount => 1,
        < LargeLiteralCount => sizeof(ushort),
        _ => ThreeBytes,
    };

    /// <summary>Gets the width of the sequence count and the following mode byte.</summary>
    /// <param name="count">The number of sequences.</param>
    /// <returns>The header length in bytes.</returns>
    private static int GetSequenceHeaderLength(int count) => (count switch
    {
        < MediumSequenceCount => 1,
        < LargeSequenceCount => sizeof(ushort),
        _ => ThreeBytes,
    }) + 1;

    /// <summary>Writes the compact little-endian header for a raw literal section.</summary>
    /// <param name="destination">The compressed block candidate starting at its first header.</param>
    /// <param name="count">The number of raw literals.</param>
    /// <param name="headerLength">The byte width of this literal header.</param>
    private static void WriteLiteralHeader(Span<byte> destination, int count, int headerLength)
    {
        const int ShortShift = 3;
        const int ExtendedShift = 4;
        const int MediumFormat = 0x04;
        const int LargeFormat = 0x0C;
        var header = headerLength switch
        {
            1 => count << ShortShift,
            sizeof(ushort) => (count << ExtendedShift) | MediumFormat,
            _ => (count << ExtendedShift) | LargeFormat,
        };

        for (var index = 0; index < headerLength; index++)
        {
            destination[index] = (byte)header;
            header >>= ByteBits;
        }
    }

    /// <summary>Copies the source bytes not reconstructed by the match instructions.</summary>
    /// <param name="source">The uncompressed block.</param>
    /// <param name="matches">The chosen match instructions in source order.</param>
    /// <param name="destination">Storage for the raw literal bytes.</param>
    private static void WriteLiterals(ReadOnlySpan<byte> source, ReadOnlySpan<ZstandardEncodeMatch> matches, Span<byte> destination)
    {
        foreach (var match in matches)
        {
            source.Slice(match.LiteralStart, match.LiteralLength).CopyTo(destination);
            destination = destination[match.LiteralLength..];
        }

        source[^destination.Length..].CopyTo(destination);
    }

    /// <summary>Writes the compact sequence count and selects all three predefined decoding tables.</summary>
    /// <param name="destination">The exact space for the count and mode byte.</param>
    /// <param name="count">The number of sequences.</param>
    private static void WriteSequenceHeader(Span<byte> destination, int count)
    {
        if (count < MediumSequenceCount)
        {
            destination[0] = (byte)count;
        }
        else if (count < LargeSequenceCount)
        {
            destination[0] = (byte)((count >> ByteBits) + MediumSequenceCount);
            destination[1] = (byte)count;
        }
        else
        {
            destination[0] = byte.MaxValue;
            BinaryPrimitives.WriteUInt16LittleEndian(destination[1..], (ushort)(count - LargeSequenceCount));
        }

        destination[^1] = 0;
    }
}
