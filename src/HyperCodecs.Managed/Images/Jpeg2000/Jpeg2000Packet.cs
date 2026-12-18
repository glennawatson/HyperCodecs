// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>A code-block's contribution to an Annex B.10 packet.</summary>
/// <param name="Offset">The number of packet-header bytes.</param>
/// <param name="Length">The compressed code-block length.</param>
/// <param name="Passes">The number of included coding passes.</param>
/// <param name="BitPlanes">The number of significant magnitude planes.</param>
internal readonly record struct Jpeg2000Packet(int Offset, int Length, int Passes, int BitPlanes)
{
    /// <summary>The minimum first header byte with the packet presence bit set.</summary>
    internal const byte Present = 0x80;

    /// <summary>The initial length-indicator state of each code-block (T.800 B.10.7.1).</summary>
    internal const int InitialLengthBits = 3;

    /// <summary>The largest run of empty headers scanned between cancellation checks.</summary>
    internal const int MaximumEmptyRun = 4096;

    /// <summary>Scans consecutive one-byte empty headers without constructing packet state (T.800 B.10).</summary>
    /// <param name="source">The remaining data, starting with an empty unmarked packet.</param>
    /// <param name="remaining">The number of packets left in the traversal.</param>
    /// <returns>The number of empty packets consumed before a nonempty header or the scan limit.</returns>
    internal static int CountEmptyPackets(ReadOnlySpan<byte> source, int remaining)
    {
        var limit = Math.Min(source.Length, Math.Min(remaining, MaximumEmptyRun));
        var nextBody = source[1..limit].IndexOfAnyInRange(Present, byte.MaxValue);
        return nextBody < 0 ? limit : nextBody + 1;
    }

    /// <summary>Reads an empty packet header without constructing code-block state (T.800 B.10).</summary>
    /// <param name="source">The packet beginning with the presence bit.</param>
    /// <param name="requiresEndOfPacketHeader">Whether the byte-aligned header must end with EPH.</param>
    /// <returns>The length of an empty packet, or zero if the packet has a body.</returns>
    /// <exception cref="InvalidDataException">The header or the required EPH is missing.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int EmptyHeaderLength(ReadOnlySpan<byte> source, bool requiresEndOfPacketHeader) => EmptyHeaderLength(source, requiresEndOfPacketHeader, false);

    /// <summary>Reads the empty header framing with optional physical-end recovery.</summary>
    /// <param name="source">The packet header bytes.</param>
    /// <param name="requiresEndOfPacketHeader">Whether EPH terminates each packet header.</param>
    /// <param name="abbreviated">Whether the header can end at physical EOF.</param>
    /// <returns>The length of an empty packet header, or zero for a nonempty packet.</returns>
    /// <exception cref="InvalidDataException">The header is missing.</exception>
    /// <exception cref="EndOfStreamException">The packet header was cut at physical EOF.</exception>
    internal static int EmptyHeaderLength(ReadOnlySpan<byte> source, bool requiresEndOfPacketHeader, bool abbreviated)
    {
        if (source.IsEmpty)
        {
            if (abbreviated)
            {
                throw new EndOfStreamException("The embedded JPEG 2000 packet header is missing at the end of the stream.");
            }

            throw new InvalidDataException("Truncated JPEG 2000 packet header.");
        }

        return source[0] >= Present ? 0 : FinishHeader(source, 1, requiresEndOfPacketHeader, abbreviated);
    }

    /// <summary>Reads a packet when each subband contains at most one block.</summary>
    /// <param name="source">The packet header and its body.</param>
    /// <param name="bands">The subbands present in this resolution.</param>
    /// <param name="contributions">Storage for each band's code-block contribution.</param>
    /// <param name="requiresEndOfPacketHeader">Whether EPH follows the byte-aligned packet header.</param>
    /// <returns>The length of the encoded packet.</returns>
    /// <exception cref="InvalidDataException">The packet is incomplete or inconsistent.</exception>
    internal static int Read(ReadOnlySpan<byte> source, ReadOnlySpan<Jpeg2000TileBand> bands, Span<Jpeg2000Packet> contributions, bool requiresEndOfPacketHeader)
    {
        var reader = new Jpeg2000PacketHeaderBits(source);
        contributions.Clear();
        if (reader.ReadBit() == 0)
        {
            return reader.EndHeader(requiresEndOfPacketHeader);
        }

        for (var index = 0; index < bands.Length; index++)
        {
            var band = bands[index];
            if (band.Width == 0 || band.Height == 0 || reader.ReadBit() == 0)
            {
                continue;
            }

            var nominal = band.Quantization.CodedBitPlanes;
            var missing = reader.ReadUnary(0, nominal);
            contributions[index] = ReadCodeBlock(ref reader, nominal - missing);
        }

        return SetBodyOffsets(source, reader.EndHeader(requiresEndOfPacketHeader), contributions);
    }

    /// <summary>Reads a packet whose subbands can have multiple code-blocks.</summary>
    /// <param name="source">The packet header and body.</param>
    /// <param name="bands">The subband rectangles and coefficient depths.</param>
    /// <param name="grids">The code-block grid for each band, in packet order.</param>
    /// <param name="contributions">The caller's storage for all potential contributions.</param>
    /// <param name="treeStorage">Reusable node states for the inclusion and zero-plane trees.</param>
    /// <param name="requiresEndOfPacketHeader">Whether EPH follows the byte-aligned packet header.</param>
    /// <param name="token">Cancels traversing subbands and their block rows.</param>
    /// <returns>The number of bytes consumed.</returns>
    internal static int Read(
        ReadOnlySpan<byte> source,
        ReadOnlySpan<Jpeg2000TileBand> bands,
        ReadOnlySpan<ImageSize> grids,
        Span<Jpeg2000Packet> contributions,
        Span<byte> treeStorage,
        bool requiresEndOfPacketHeader,
        CancellationToken token)
    {
        var reader = new Jpeg2000PacketHeaderBits(source);
        contributions.Clear();
        if (reader.ReadBit() == 0)
        {
            return reader.EndHeader(requiresEndOfPacketHeader);
        }

        var start = 0;
        for (var band = 0; band < bands.Length; band++)
        {
            var grid = grids[band];
            var count = grid.Width * grid.Height;
            if (count != 0)
            {
                ReadSubband(ref reader, grid, bands[band].Quantization.CodedBitPlanes, contributions.Slice(start, count), treeStorage, token);
            }

            start += count;
        }

        return SetBodyOffsets(source, reader.EndHeader(requiresEndOfPacketHeader), contributions);
    }

    /// <summary>Rejects more coding passes than fit the code-block's available magnitude planes (T.800 Annex D.2).</summary>
    /// <param name="passes">The cumulative number of coding passes.</param>
    /// <param name="planes">The significant magnitude planes.</param>
    /// <exception cref="InvalidDataException">The number of coding passes is excessive.</exception>
    internal static void ValidatePasses(int passes, int planes)
    {
        const int PassesPerPlane = 3;
        if (passes > 1 + ((planes - 1) * PassesPerPlane))
        {
            throw new InvalidDataException("The JPEG 2000 packet indicates too many coding passes.");
        }
    }

    /// <summary>Reads the contribution length and carries Lblock into the next layer (T.800 B.10.7.1).</summary>
    /// <param name="reader">The packet header reader.</param>
    /// <param name="passes">The coding passes newly included in this packet.</param>
    /// <param name="lengthBits">The block's current Lblock field.</param>
    /// <returns>The length of this contribution.</returns>
    /// <exception cref="InvalidDataException">The field or contribution exceeds the bounded source.</exception>
    internal static int ReadLength(ref Jpeg2000PacketHeaderBits reader, int passes, ref int lengthBits)
    {
        ReadLengthIncrement(ref reader, ref lengthBits);
        return ReadSegmentLength(ref reader, passes, lengthBits);
    }

    /// <summary>Reads the single Lblock increment preceding the current block's segment lengths (T.800 B.10.8).</summary>
    /// <param name="reader">The packet header reader.</param>
    /// <param name="lengthBits">The persistent Lblock state.</param>
    internal static void ReadLengthIncrement(ref Jpeg2000PacketHeaderBits reader, ref int lengthBits) =>
        lengthBits += reader.ReadUnary(1, int.MaxValue - lengthBits);

    /// <summary>Reads the byte length for one segment after the block's Lblock increment (T.800 B-19).</summary>
    /// <param name="reader">The packet header reader.</param>
    /// <param name="passes">The added coding passes in this segment.</param>
    /// <param name="lengthBits">The updated Lblock state.</param>
    /// <returns>The length of the segment contribution.</returns>
    /// <exception cref="InvalidDataException">The field or contribution exceeds the bounded source.</exception>
    internal static int ReadSegmentLength(ref Jpeg2000PacketHeaderBits reader, int passes, int lengthBits)
    {
        const int ValueBits = 31;
        var passBits = BitOperations.Log2((uint)passes);
        if (lengthBits > int.MaxValue - passBits)
        {
            throw new InvalidDataException("The JPEG 2000 code-block length field is too wide.");
        }

        var fieldWidth = lengthBits + passBits;
        for (var remaining = fieldWidth; remaining > ValueBits; remaining--)
        {
            if (reader.ReadBit() != 0)
            {
                throw new InvalidDataException("The JPEG 2000 code-block length exceeds the source size.");
            }
        }

        return reader.ReadBits(Math.Min(fieldWidth, ValueBits));
    }

    /// <summary>Reads the coding-pass count codeword from Table B.4.</summary>
    /// <param name="reader">The packet header reader.</param>
    /// <returns>The number of added coding passes.</returns>
    internal static int ReadPasses(ref Jpeg2000PacketHeaderBits reader)
    {
        const int Two = 2;
        const int ShortBase = 3;
        const int MediumBase = 6;
        const int MediumWidth = 5;
        const int LongBase = 37;
        const int LongWidth = 7;
        if (reader.ReadBit() == 0)
        {
            return 1;
        }

        if (reader.ReadBit() == 0)
        {
            return Two;
        }

        var extra = reader.ReadBits(Two);
        if (extra != ShortBase)
        {
            return ShortBase + extra;
        }

        extra = reader.ReadBits(MediumWidth);
        return extra < 0x1F ? MediumBase + extra : LongBase + reader.ReadBits(LongWidth);
    }

    /// <summary>Checks that the body length matches the tile data.</summary>
    /// <param name="source">The whole packet.</param>
    /// <param name="offset">The byte offset of the packet body.</param>
    /// <param name="length">The length of the packet body.</param>
    /// <exception cref="InvalidDataException">The length is invalid or the body ends in a forbidden FF byte.</exception>
    internal static void CheckBody(ReadOnlySpan<byte> source, int offset, int length)
    {
        if (source.Length - offset < length)
        {
            throw new InvalidDataException("The JPEG 2000 code-block contribution extends past its packet data.");
        }

        if (length > 0 && source[offset + length - 1] == 0xFF)
        {
            throw new InvalidDataException("The JPEG 2000 code-block contribution ends in a forbidden FF byte.");
        }
    }

    /// <summary>Consumes the EPH delimiter when required by COD (T.800 A.8.2).</summary>
    /// <param name="source">The packet starting at the first header byte.</param>
    /// <param name="offset">The first byte after the aligned header.</param>
    /// <param name="requiresEndOfPacketHeader">Whether the EPH delimiter is required.</param>
    /// <param name="abbreviated">Whether the delimiter may be physically truncated.</param>
    /// <returns>The position of the packet body.</returns>
    /// <exception cref="InvalidDataException">The required EPH delimiter is absent.</exception>
    /// <exception cref="EndOfStreamException">The physical end cuts through the required delimiter.</exception>
    internal static int FinishHeader(ReadOnlySpan<byte> source, int offset, bool requiresEndOfPacketHeader, bool abbreviated)
    {
        if (!requiresEndOfPacketHeader)
        {
            return offset;
        }

        ReadOnlySpan<byte> marker = [0xFF, 0x92];
        var remaining = source[offset..];
        if (abbreviated && remaining.Length < marker.Length && marker.StartsWith(remaining))
        {
            throw new EndOfStreamException("The embedded JPEG 2000 packet ends inside EPH.");
        }

        return remaining.StartsWith(marker)
            ? offset + marker.Length
            : throw new InvalidDataException("Missing JPEG 2000 end-of-packet-header marker.");
    }

    /// <summary>Reads the inclusion and zero-plane trees for a subband in the first layer (T.800 B.10.4–5).</summary>
    /// <param name="reader">The current position in the packet header.</param>
    /// <param name="grid">The nonempty code-block grid.</param>
    /// <param name="nominalPlanes">The coefficient depth signaled for the subband.</param>
    /// <param name="contributions">The output for this band's code-blocks in raster order.</param>
    /// <param name="storage">Scratch states for both tag trees.</param>
    /// <param name="token">Cancels traversing block rows.</param>
    private static void ReadSubband(
        scoped ref Jpeg2000PacketHeaderBits reader,
        ImageSize grid,
        int nominalPlanes,
        scoped Span<Jpeg2000Packet> contributions,
        scoped Span<byte> storage,
        CancellationToken token)
    {
        Span<Jpeg2000TagTreeLevel> layout = stackalloc Jpeg2000TagTreeLevel[Jpeg2000TagTree.MaximumLevels];
        var levels = layout[..Jpeg2000TagTree.Describe(grid, layout)];
        var nodes = levels[^1].Offset + 1;
        var included = storage[..nodes];
        var missing = storage.Slice(nodes, nodes);
        included.Clear();
        missing.Clear();
        for (var y = 0; y < grid.Height; y++)
        {
            token.ThrowIfCancellationRequested();
            for (var x = 0; x < grid.Width; x++)
            {
                if (Jpeg2000TagTree.Read(ref reader, included, levels, x, y, 1, Jpeg2000TagTree.ByteKnown) != 0)
                {
                    continue;
                }

                var zeroPlanes = Jpeg2000TagTree.Read(ref reader, missing, levels, x, y, nominalPlanes, Jpeg2000TagTree.ByteKnown);
                contributions[(y * grid.Width) + x] = ReadCodeBlock(ref reader, nominalPlanes - zeroPlanes);
            }
        }
    }

    /// <summary>Checks and assigns each contribution's position after the byte-aligned packet header.</summary>
    /// <param name="source">The packet and possible following data.</param>
    /// <param name="offset">The end of the packet header.</param>
    /// <param name="contributions">The code-block contributions in packet order.</param>
    /// <returns>The offset just past the packet body.</returns>
    private static int SetBodyOffsets(ReadOnlySpan<byte> source, int offset, Span<Jpeg2000Packet> contributions)
    {
        for (var index = 0; index < contributions.Length; index++)
        {
            var contribution = contributions[index];
            CheckBody(source, offset, contribution.Length);
            contributions[index] = contribution with { Offset = offset };
            offset += contribution.Length;
        }

        return offset;
    }

    /// <summary>Reads the header of one included code-block after its inclusion bit.</summary>
    /// <param name="reader">The packet header reader.</param>
    /// <param name="planes">The number of non-leading-zero bit planes.</param>
    /// <returns>The decoding parameters of the code-block.</returns>
    /// <exception cref="InvalidDataException">The code-block has too many passes.</exception>
    private static Jpeg2000Packet ReadCodeBlock(ref Jpeg2000PacketHeaderBits reader, int planes)
    {
        var passes = ReadPasses(ref reader);
        ValidatePasses(passes, planes);
        var lengthBits = InitialLengthBits;
        return new(0, ReadLength(ref reader, passes, ref lengthBits), passes, planes);
    }
}
