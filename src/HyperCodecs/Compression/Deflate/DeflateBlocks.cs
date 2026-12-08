// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Compression.Deflate;

/// <summary>Expands the three block types in RFC 1951 §3.2 into caller-owned output and history.</summary>
internal static class DeflateBlocks
{
    /// <summary>The symbol that ends a compressed block.</summary>
    internal const int EndOfBlock = 256;

    /// <summary>The first symbol that copies a match rather than writing a literal.</summary>
    private const int FirstLengthCode = EndOfBlock + 1;

    /// <summary>The last length symbol, which always copies 258 bytes.</summary>
    private const int LastLengthCode = 285;

    /// <summary>The first reserved distance symbol.</summary>
    private const int ReservedDistance = 30;

    /// <summary>The shortest length represented by a match.</summary>
    private const int MinimumMatch = 3;

    /// <summary>The length represented by the final length symbol.</summary>
    private const int MaximumMatch = 258;

    /// <summary>The output interval for cancellation and overrun checks.</summary>
    private const int CheckInterval = 4096;

    /// <summary>The number of bits in BFINAL and BTYPE.</summary>
    private const int BlockHeaderBits = 3;

    /// <summary>The BTYPE for a byte-aligned, uncompressed block.</summary>
    private const int StoredBlock = 0;

    /// <summary>The BTYPE for a fixed Huffman block.</summary>
    private const int FixedBlock = 1;

    /// <summary>The BTYPE for a dynamic Huffman block.</summary>
    private const int DynamicBlock = 2;

    /// <summary>Reads all blocks through BFINAL, retaining output across block boundaries.</summary>
    /// <param name="reader">The reader positioned before the first block.</param>
    /// <param name="destination">The required output space.</param>
    /// <param name="window">The allowed window size in bytes.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <exception cref="InvalidDataException">The blocks are malformed or do not fill the declared output.</exception>
    internal static void Decode(scoped ref LeastSignificantBitReader reader, scoped Span<byte> destination, int window, CancellationToken token)
    {
        var position = 0;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var header = reader.Read(BlockHeaderBits);
            DecodeBlock(ref reader, header >> 1, destination, ref position, window, token);
            if ((header & 1) != 0)
            {
                break;
            }
        }

        if (reader.IsOverrun || position != destination.Length)
        {
            throw new InvalidDataException("The Deflate blocks do not match the declared output length.");
        }
    }

    /// <summary>Reads a fixed or dynamic Huffman block through its end-of-block code.</summary>
    /// <param name="reader">The reader positioned at the first symbol in the block.</param>
    /// <param name="literals">The literal and length alphabet.</param>
    /// <param name="distances">The alphabet for match distances.</param>
    /// <param name="destination">The full output and prior match history.</param>
    /// <param name="position">The offset of the next output byte, advanced as bytes are written.</param>
    /// <param name="window">The largest allowed distance from the current position.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <exception cref="InvalidDataException">The block attempts to write past the end of the output.</exception>
    internal static void DecodeCompressed(
        scoped ref LeastSignificantBitReader reader,
        scoped DeflateCodeBook literals,
        scoped DeflateCodeBook distances,
        scoped Span<byte> destination,
        ref int position,
        int window,
        CancellationToken token)
    {
        var offset = position;
        var checkpoint = offset;
        while (true)
        {
            var symbol = DeflateHuffman.Read(ref reader, literals);
            if (symbol == EndOfBlock)
            {
                position = offset;
                return;
            }

            if (symbol < EndOfBlock)
            {
                if (offset >= destination.Length)
                {
                    throw new InvalidDataException("Deflate literal exceeds the output size.");
                }

                destination[offset] = (byte)symbol;
                offset++;
            }
            else
            {
                var length = ReadLength(ref reader, symbol);
                var distance = ReadDistance(ref reader, distances);
                WriteMatch(destination, offset, length, distance, window);
                offset += length;
            }

            if (offset - checkpoint < CheckInterval)
            {
                continue;
            }

            token.ThrowIfCancellationRequested();
            CheckOverrun(ref reader);
            checkpoint = offset;
        }
    }

    /// <summary>Dispatches one block according to BTYPE.</summary>
    /// <param name="reader">The reader positioned after the block header.</param>
    /// <param name="type">The BTYPE bits.</param>
    /// <param name="destination">The full output and prior match history.</param>
    /// <param name="position">The offset of the next output byte.</param>
    /// <param name="window">The largest allowed distance from the current position.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <exception cref="InvalidDataException">BTYPE is reserved.</exception>
    private static void DecodeBlock(scoped ref LeastSignificantBitReader reader, uint type, scoped Span<byte> destination, ref int position, int window, CancellationToken token)
    {
        CheckOverrun(ref reader);
        switch (type)
        {
            case StoredBlock:
            {
                position += ReadStored(ref reader, destination[position..]);
                break;
            }

            case FixedBlock:
            {
                DecodeCompressed(ref reader, FixedDeflateCodes.Literals, FixedDeflateCodes.Distances, destination, ref position, window, token);
                break;
            }

            case DynamicBlock:
            {
                DeflateDynamicBlock.Decode(ref reader, destination, ref position, window, token);
                break;
            }

            default:
            {
                throw new InvalidDataException("Reserved Deflate block type.");
            }
        }
    }

    /// <summary>Copies a stored block as defined by RFC 1951 §3.2.4.</summary>
    /// <param name="reader">The reader following the block header, before byte alignment.</param>
    /// <param name="destination">The unwritten output space.</param>
    /// <returns>The number of bytes written.</returns>
    /// <exception cref="InvalidDataException">LEN conflicts with NLEN or exceeds the output.</exception>
    private static int ReadStored(scoped ref LeastSignificantBitReader reader, scoped Span<byte> destination)
    {
        var lengths = reader.ReadAligned(sizeof(uint));
        var length = BinaryPrimitives.ReadUInt16LittleEndian(lengths);
        var complement = BinaryPrimitives.ReadUInt16LittleEndian(lengths[sizeof(ushort)..]);
        if ((length ^ complement) != ushort.MaxValue || length > destination.Length)
        {
            throw new InvalidDataException("Invalid Deflate stored block length.");
        }

        reader.ReadAligned(length).CopyTo(destination);
        return length;
    }

    /// <summary>Decodes the length bases and extra bits in RFC 1951 §3.2.5.</summary>
    /// <param name="reader">The reader positioned at the match length extra bits.</param>
    /// <param name="symbol">The length alphabet symbol.</param>
    /// <returns>The number of bytes to copy.</returns>
    /// <exception cref="InvalidDataException">The symbol is one of the reserved fixed codes.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ReadLength(scoped ref LeastSignificantBitReader reader, int symbol)
    {
        const int ShortLengths = 8;
        const int GroupShift = 2;
        const int GroupWidth = 1 << GroupShift;
        var index = symbol - FirstLengthCode;
        if (index < ShortLengths)
        {
            return index + MinimumMatch;
        }

        if (symbol >= LastLengthCode)
        {
            return symbol == LastLengthCode ? MaximumMatch : throw new InvalidDataException("Reserved Deflate length code.");
        }

        var extra = (index >> GroupShift) - 1;
        return ((GroupWidth + (index & (GroupWidth - 1))) << extra) + MinimumMatch + (int)reader.Read(extra);
    }

    /// <summary>Decodes the distance bases and extra bits in RFC 1951 §3.2.5.</summary>
    /// <param name="reader">The reader positioned at the distance Huffman code.</param>
    /// <param name="book">The distance alphabet.</param>
    /// <returns>The backward match distance.</returns>
    /// <exception cref="InvalidDataException">The distance symbol is reserved.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ReadDistance(scoped ref LeastSignificantBitReader reader, scoped DeflateCodeBook book)
    {
        const int ShortDistances = 4;
        const int GroupWidth = 2;
        var symbol = DeflateHuffman.Read(ref reader, book);
        if (symbol < ShortDistances)
        {
            return symbol + 1;
        }

        if (symbol >= ReservedDistance)
        {
            throw new InvalidDataException("Reserved Deflate distance code.");
        }

        var extra = (symbol >> 1) - 1;
        return ((GroupWidth + (symbol & 1)) << extra) + 1 + (int)reader.Read(extra);
    }

    /// <summary>Copies a match, allowing its bytes to extend into the run being written.</summary>
    /// <param name="destination">The complete output and its already written history.</param>
    /// <param name="offset">The current output position.</param>
    /// <param name="length">The number of bytes to copy.</param>
    /// <param name="distance">The number of valid history bytes between the source and output.</param>
    /// <param name="window">The maximum permitted history distance.</param>
    /// <exception cref="InvalidDataException">The match lies outside the available history or output.</exception>
    private static void WriteMatch(Span<byte> destination, int offset, int length, int distance, int window)
    {
        if (distance > offset || distance > window || length > destination.Length - offset)
        {
            throw new InvalidDataException("Deflate match exceeds the window or output boundary.");
        }

        var target = destination.Slice(offset, length);
        if (distance == 1)
        {
            target.Fill(destination[offset - 1]);
            return;
        }

        // Grow an overlapping match in nonoverlapping copies so the runtime can use vector moves.
        var written = Math.Min(distance, length);
        destination.Slice(offset - distance, written).CopyTo(target);
        while (written < target.Length)
        {
            var next = Math.Min(written, target.Length - written);
            target[..next].CopyTo(target[written..]);
            written += next;
        }
    }

    /// <summary>Checks that none of the consumed bits came from past the end of the input.</summary>
    /// <param name="reader">The current bit reservoir.</param>
    /// <exception cref="InvalidDataException">The input has already ended.</exception>
    private static void CheckOverrun(scoped ref LeastSignificantBitReader reader)
    {
        if (reader.IsOverrun)
        {
            throw new InvalidDataException("Truncated Deflate block.");
        }
    }
}
