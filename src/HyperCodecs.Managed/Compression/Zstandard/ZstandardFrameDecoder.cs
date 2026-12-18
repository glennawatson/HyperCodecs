// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Compression.Zstandard;

/// <summary>Decodes a Zstandard frame without a runtime codec or external dictionary.</summary>
internal static class ZstandardFrameDecoder
{
    /// <summary>The specified content size shift for this layout.</summary>
    private const int ContentSizeShift = 6;

    /// <summary>The dictionary flag mask used to read the packed bits.</summary>
    private const int DictionaryFlagMask = 0x03;

    /// <summary>The single segment flag used to read the packed bits.</summary>
    private const int SingleSegmentFlag = 0x20;

    /// <summary>The reserved flag used to read the packed bits.</summary>
    private const int ReservedFlag = 0x08;

    /// <summary>The checksum flag used to read the packed bits.</summary>
    private const int ChecksumFlag = 0x04;

    /// <summary>The block header size in bytes.</summary>
    private const int BlockHeaderLength = 3;

    /// <summary>The block type mask used to read the packed bits.</summary>
    private const int BlockTypeMask = 0x03;

    /// <summary>The specified block header bits for this layout.</summary>
    private const int BlockHeaderBits = 3;

    /// <summary>The Zstandard block type for raw data.</summary>
    private const int Raw = 0;

    /// <summary>The Zstandard block type for compressed data.</summary>
    private const int Compressed = 2;

    /// <summary>The specified maximum block size for this layout.</summary>
    private const int MaximumBlockSize = 128 * 1024;

    /// <summary>The specified content size bias for this layout.</summary>
    private const int ContentSizeBias = 256;

    /// <summary>Decodes a frame and verifies its optional content checksum.</summary>
    /// <param name="source">The frame including its identifier.</param>
    /// <param name="destination">The available expanded frame bytes.</param>
    /// <param name="token">Cancels decoding between blocks.</param>
    /// <returns>The number of bytes consumed and written.</returns>
    internal static ZstandardFrameSize Decode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken token)
    {
        var data = source[sizeof(uint)..];
        var header = ReadHeader(ref data);
        var written = DecodeBlocks(ref data, destination, header, token);
        ValidateFrame(ref data, header, destination[..written], token);
        return new(source.Length - data.Length, written);
    }

    /// <summary>Reads plain blocks without reserving entropy scratch until the first compressed block.</summary>
    /// <param name="data">The unread frame bytes starting at the first block header.</param>
    /// <param name="destination">The available expanded frame bytes.</param>
    /// <param name="header">The decoded frame limits.</param>
    /// <param name="token">Cancels decoding between blocks.</param>
    /// <returns>The number of bytes written to the frame.</returns>
    private static int DecodeBlocks(ref ReadOnlySpan<byte> data, Span<byte> destination, in FrameHeader header, CancellationToken token)
    {
        var written = 0;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var block = ReadBlock(ref data, header.MaximumBlockLength);
            if (block.Type == Compressed)
            {
                return DecodeCompressedTail(ref data, destination, header, block, written, token);
            }

            written += ExpandPlainBlock(ref data, destination[written..], block);
            if (block.IsFinal)
            {
                return written;
            }
        }
    }

    /// <summary>Decodes the remaining blocks while keeping the current trees and match history.</summary>
    /// <param name="data">The unread frame bytes starting at the first compressed block payload.</param>
    /// <param name="destination">The frame output and its already restored history.</param>
    /// <param name="header">The decoded frame limits.</param>
    /// <param name="block">The first compressed block header.</param>
    /// <param name="written">The number of bytes produced by previous blocks.</param>
    /// <param name="token">Cancels decoding between blocks and sequences.</param>
    /// <returns>The number of bytes written to the frame.</returns>
    [SkipLocalsInit]
    private static int DecodeCompressedTail(
        ref ReadOnlySpan<byte> data,
        Span<byte> destination,
        in FrameHeader header,
        BlockHeader block,
        int written,
        CancellationToken token)
    {
        var scratch = ArrayPool<byte>.Shared.Rent(header.MaximumBlockLength);
        try
        {
            // Each entropy table is fully written before its states can be read or repeated.
            Span<ushort> prefixTable = stackalloc ushort[ZstandardHuffmanTable.MaximumEntries];
            Span<ZstandardFiniteStateEntry> sequenceTables = stackalloc ZstandardFiniteStateEntry[ZstandardSequenceTables.TotalEntries];
            var compressed = new ZstandardCompressedBlock(scratch.AsSpan(0, header.MaximumBlockLength), prefixTable, sequenceTables);
            while (true)
            {
                token.ThrowIfCancellationRequested();
                var end = written + Math.Min(header.MaximumBlockLength, destination.Length - written);
                written = block.Type == Compressed
                    ? compressed.Decode(Take(ref data, block.Length), destination, new(written, end, header.WindowSize), token)
                    : written + ExpandPlainBlock(ref data, destination[written..], block);
                if (block.IsFinal)
                {
                    return written;
                }

                block = ReadBlock(ref data, header.MaximumBlockLength);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(scratch);
        }
    }

    /// <summary>Reads the frame header, including its window size and optional content length.</summary>
    /// <param name="data">The frame bytes after the magic number.</param>
    /// <returns>The decoded frame header.</returns>
    /// <exception cref="InvalidDataException">The header is truncated or uses a reserved flag.</exception>
    /// <exception cref="NotSupportedException">The frame requires a dictionary.</exception>
    private static FrameHeader ReadHeader(ref ReadOnlySpan<byte> data)
    {
        var flags = Take(ref data, 1)[0];
        if ((flags & ReservedFlag) != 0)
        {
            throw new InvalidDataException("Reserved Zstandard frame flag is set.");
        }

        var singleSegment = (flags & SingleSegmentFlag) != 0;
        var window = singleSegment ? 0 : GetWindowSize(Take(ref data, 1)[0]);
        var dictionaryLength = (flags & DictionaryFlagMask) switch
        {
            0 => 0,
            1 => 1,
            0x02 => sizeof(ushort),
            _ => sizeof(uint),
        };
        if (Take(ref data, dictionaryLength).ContainsAnyExcept((byte)0))
        {
            throw new NotSupportedException("A Zstandard frame requires a dictionary.");
        }

        var contentLength = ReadContentSize(ref data, flags >> ContentSizeShift, singleSegment);
        var windowSize = singleSegment ? contentLength.GetValueOrDefault() : window;
        return new(contentLength, windowSize, (int)Math.Min(windowSize, MaximumBlockSize), (flags & ChecksumFlag) != 0);
    }

    /// <summary>Decodes the RFC 8878 window exponent and mantissa.</summary>
    /// <param name="descriptor">The stored window descriptor.</param>
    /// <returns>The number of history bytes represented by the window.</returns>
    private static ulong GetWindowSize(byte descriptor)
    {
        const int MantissaBits = 3;
        const int MinimumWindowLog = 10;
        const int MantissaMask = 7;
        var windowBase = 1UL << (MinimumWindowLog + (descriptor >> MantissaBits));
        return windowBase + ((windowBase >> MantissaBits) * (uint)(descriptor & MantissaMask));
    }

    /// <summary>Reads the frame size variant selected by the header flags.</summary>
    /// <param name="data">The unread bytes beginning at the optional content size.</param>
    /// <param name="flag">The frame content-size flag.</param>
    /// <param name="singleSegment">Whether one-byte content size is present for flag zero.</param>
    /// <returns>The optional declared frame length.</returns>
    private static ulong? ReadContentSize(ref ReadOnlySpan<byte> data, int flag, bool singleSegment) => flag switch
    {
        0 => singleSegment ? Take(ref data, 1)[0] : null,
        1 => (uint)BinaryPrimitives.ReadUInt16LittleEndian(Take(ref data, sizeof(ushort))) + ContentSizeBias,
        0x02 => BinaryPrimitives.ReadUInt32LittleEndian(Take(ref data, sizeof(uint))),
        _ => BinaryPrimitives.ReadUInt64LittleEndian(Take(ref data, sizeof(ulong))),
    };

    /// <summary>Reads a block's type, bounded size and final flag.</summary>
    /// <param name="data">The unread bytes starting with a block header.</param>
    /// <param name="maximum">The largest block allowed by this frame.</param>
    /// <returns>The validated block header.</returns>
    /// <exception cref="InvalidDataException">The block has an invalid length or type.</exception>
    private static BlockHeader ReadBlock(ref ReadOnlySpan<byte> data, int maximum)
    {
        var block = Take(ref data, BlockHeaderLength);
        var typeAndLength = block[0] | (block[1] << 0x08) | (block[0x02] << 0x10);
        var length = typeAndLength >> BlockHeaderBits;
        var type = (typeAndLength >> 1) & BlockTypeMask;
        if (length > maximum || type > Compressed)
        {
            throw new InvalidDataException("Invalid Zstandard block header.");
        }

        return new(type, length, (typeAndLength & 1) != 0);
    }

    /// <summary>Copies an uncompressed block or fills a run-length block.</summary>
    /// <param name="data">The unread stored bytes.</param>
    /// <param name="destination">The remaining frame output.</param>
    /// <param name="block">The type and expanded size of the block.</param>
    /// <returns>The number of bytes written.</returns>
    /// <exception cref="InvalidDataException">The output cannot hold the block.</exception>
    private static int ExpandPlainBlock(ref ReadOnlySpan<byte> data, Span<byte> destination, BlockHeader block)
    {
        if (block.Length > destination.Length)
        {
            throw new InvalidDataException("A Zstandard block expands beyond the available destination.");
        }

        if (block.Type == Raw)
        {
            Take(ref data, block.Length).CopyTo(destination);
        }
        else
        {
            destination[..block.Length].Fill(Take(ref data, 1)[0]);
        }

        return block.Length;
    }

    /// <summary>Checks the frame's declared size and optional checksum.</summary>
    /// <param name="data">The remaining compressed bytes.</param>
    /// <param name="header">The validated frame header.</param>
    /// <param name="decoded">The bytes decoded from this frame.</param>
    /// <param name="token">Cancels checksum calculation.</param>
    /// <exception cref="InvalidDataException">The frame length or content checksum does not match the decoded bytes.</exception>
    private static void ValidateFrame(ref ReadOnlySpan<byte> data, in FrameHeader header, ReadOnlySpan<byte> decoded, CancellationToken token)
    {
        if (header.ContentLength is { } declared && declared != (ulong)decoded.Length)
        {
            throw new InvalidDataException("The Zstandard frame does not match its declared content length.");
        }

        if (!header.Checksum)
        {
            return;
        }

        var expected = BinaryPrimitives.ReadUInt32LittleEndian(Take(ref data, sizeof(uint)));
        if (expected != ZstandardChecksum.LowBits(decoded, token))
        {
            throw new InvalidDataException("The Zstandard content checksum does not match.");
        }
    }

    /// <summary>Advances over validated bytes.</summary>
    /// <param name="data">The unread bytes.</param>
    /// <param name="length">The length to read.</param>
    /// <returns>The requested bytes.</returns>
    /// <exception cref="InvalidDataException">The compressed bytes end before the requested length.</exception>
    private static ReadOnlySpan<byte> Take(ref ReadOnlySpan<byte> data, int length)
    {
        if (length > data.Length)
        {
            throw new InvalidDataException("Truncated Zstandard frame.");
        }

        var part = data[..length];
        data = data[length..];
        return part;
    }

    /// <summary>The decoded limits and checksum mode of a single frame.</summary>
    /// <param name="ContentLength">The exact decoded length, if declared.</param>
    /// <param name="WindowSize">The furthest distance from which a match can copy.</param>
    /// <param name="MaximumBlockLength">The maximum decoded bytes allowed per block.</param>
    /// <param name="Checksum">Whether the frame includes an XXH64 checksum trailer.</param>
    private readonly record struct FrameHeader(ulong? ContentLength, ulong WindowSize, int MaximumBlockLength, bool Checksum);

    /// <summary>The checked size and encoding of one block.</summary>
    /// <param name="Type">The coding method of the block.</param>
    /// <param name="Length">The raw block size field.</param>
    /// <param name="IsFinal">Whether the block ends the frame.</param>
    private readonly record struct BlockHeader(int Type, int Length, bool IsFinal);
}
