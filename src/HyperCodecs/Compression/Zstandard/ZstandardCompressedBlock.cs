// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Compression.Zstandard;

/// <summary>Reuses the entropy tables and offset history across compressed blocks in one frame.</summary>
/// <param name="literalStorage">Working storage for up to one expanded block of literals.</param>
/// <param name="prefixTable">The current literal prefix decoder, shared across blocks.</param>
/// <param name="sequenceEntries">The current finite-state tables for sequence codes.</param>
internal ref struct ZstandardCompressedBlock(Span<byte> literalStorage, Span<ushort> prefixTable, Span<ZstandardFiniteStateEntry> sequenceEntries)
{
    /// <summary>The smallest value that encodes a two-byte sequence count.</summary>
    private const int ShortCountLimit = 128;

    /// <summary>The implicit part of a three-byte sequence count.</summary>
    private const int LongCountBase = 0x7F00;

    /// <summary>The shift to position the high part of a two-byte sequence count.</summary>
    private const int ByteShift = 8;

    /// <summary>The smallest match length, used to bound the number of sequences.</summary>
    private const int MinimumMatch = 3;

    /// <summary>The storage shared by all literal sections of the frame.</summary>
    private readonly Span<byte> _literalStorage = literalStorage;

    /// <summary>The current Huffman decoding table, when built.</summary>
    private readonly Span<ushort> _prefixTable = prefixTable;

    /// <summary>The last trees and initial-state sizes of all three sequence alphabets.</summary>
    private ZstandardSequenceTables _tables = new(sequenceEntries);

    /// <summary>The last match offsets from this compressed frame.</summary>
    private ZstandardRepeatOffsets _repeatOffsets = ZstandardRepeatOffsets.ForFrame();

    /// <summary>The maximum prefix width of the most recent compressed literal tree.</summary>
    private int _prefixDepth;

    /// <summary>Decodes one compressed block into the available portion of the frame output.</summary>
    /// <param name="source">The block after its fixed size and type header.</param>
    /// <param name="output">The destination for this frame, including history from earlier blocks.</param>
    /// <param name="bounds">The writable output limits and permitted history distance.</param>
    /// <param name="cancellationToken">Cancels decoding between sequences.</param>
    /// <returns>The updated output position after the block.</returns>
    /// <exception cref="InvalidDataException">The compressed block contains invalid or excessive data.</exception>
    internal int Decode(scoped ReadOnlySpan<byte> source, scoped Span<byte> output, in ZstandardOutputBounds bounds, CancellationToken cancellationToken)
    {
        var literals = ZstandardLiterals.Read(source, _literalStorage, _prefixTable, ref _prefixDepth, out var bytes);
        var sequences = source[bytes..];
        var count = ReadSequenceCount(ref sequences);
        var position = bounds.Start;
        if (count != 0)
        {
            var bits = new ZstandardReverseBits(sequences[_tables.ReadHeader(sequences)..]);
            var consumed = RestoreSequences(count, bits, literals, output, bounds, ref position, cancellationToken);
            literals = literals[consumed..];
        }
        else if (!sequences.IsEmpty)
        {
            throw new InvalidDataException("Trailing bytes in a Zstandard block with no sequences.");
        }

        if (literals.Length > bounds.End - position)
        {
            throw new InvalidDataException("Trailing Zstandard literals exceed the block's decoded size.");
        }

        literals.CopyTo(output[position..]);
        return position + literals.Length;
    }

    /// <summary>Reads the compact one-, two- or three-byte sequence count.</summary>
    /// <param name="data">The bytes following the literal section.</param>
    /// <returns>The number of sequences in the block.</returns>
    /// <exception cref="InvalidDataException">The count is incomplete.</exception>
    private static int ReadSequenceCount(scoped ref ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
        {
            throw new InvalidDataException("Missing Zstandard sequence count.");
        }

        var first = data[0];
        data = data[1..];
        return first < ShortCountLimit ? first : ReadExtendedCount(ref data, first);
    }

    /// <summary>Reads the continuation of an extended sequence count.</summary>
    /// <param name="data">The bytes following the first count byte.</param>
    /// <param name="first">The count prefix selecting a two-byte or three-byte encoding.</param>
    /// <returns>The decoded count.</returns>
    /// <exception cref="InvalidDataException">The continuation bytes are incomplete.</exception>
    private static int ReadExtendedCount(scoped ref ReadOnlySpan<byte> data, byte first)
    {
        var size = first == byte.MaxValue ? sizeof(ushort) : 1;
        if (data.Length < size)
        {
            throw new InvalidDataException("Truncated extended Zstandard sequence count.");
        }

        var count = first == byte.MaxValue ? LongCountBase + BinaryPrimitives.ReadUInt16LittleEndian(data) : ((first - ShortCountLimit) << ByteShift) + data[0];
        data = data[size..];
        return count;
    }

    /// <summary>Reads and executes all sequences, leaving unused literals for the end of the block.</summary>
    /// <param name="count">The declared sequence count.</param>
    /// <param name="bits">The reverse sequence bitstream.</param>
    /// <param name="literals">The remaining literal bytes.</param>
    /// <param name="output">The destination and previously decoded frame history.</param>
    /// <param name="bounds">The output limits for this block.</param>
    /// <param name="position">The active output index.</param>
    /// <param name="cancellationToken">Cancels between sequences.</param>
    /// <returns>The number of literal bytes consumed by the sequences.</returns>
    /// <exception cref="InvalidDataException">The block has too many sequences or extra sequence bits.</exception>
    private int RestoreSequences(
        int count,
        scoped ZstandardReverseBits bits,
        scoped ReadOnlySpan<byte> literals,
        scoped Span<byte> output,
        in ZstandardOutputBounds bounds,
        ref int position,
        CancellationToken cancellationToken)
    {
        if (count > (bounds.End - position) / MinimumMatch)
        {
            throw new InvalidDataException("Too many sequences for the Zstandard block's decoded size.");
        }

        var states = _tables.ReadInitialStates(ref bits);
        var consumed = 0;
        for (var index = 0; index < count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sequence = _tables.ReadSequence(ref states, ref bits, index + 1 < count);
            ZstandardSequenceOutput.Restore(sequence, ref _repeatOffsets, literals[consumed..], output, bounds, ref position);
            consumed += sequence.LiteralLength;
        }

        if (bits.RemainingBits != 0)
        {
            throw new InvalidDataException("Trailing bits after the final Zstandard sequence.");
        }

        return consumed;
    }
}
