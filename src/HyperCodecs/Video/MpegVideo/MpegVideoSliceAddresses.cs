// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Reads where a slice starts and the address of each macroblock in it, and checks the gaps between them.</summary>
internal static class MpegVideoSliceAddresses
{
    /// <summary>The longest macroblock address code.</summary>
    internal const int AddressBits = 11;

    /// <summary>The stuffing code permitted in MPEG-1 macroblock addresses.</summary>
    internal const uint Stuffing = 0xF;

    /// <summary>The macroblock address extension code (H.262 Table B-1).</summary>
    internal const uint Escape = 8;

    /// <summary>The number of addresses added by each escape.</summary>
    internal const int EscapeIncrement = 33;

    /// <summary>The tallest MPEG-2 picture whose slice rows fit in the start code.</summary>
    private const int ExtendedHeight = 2800;

    /// <summary>The bits of the row that the start code holds in a tall picture.</summary>
    private const int PositionBits = 7;

    /// <summary>The bits of the row that follow the start code in a tall picture.</summary>
    private const int ExtensionBits = 3;

    /// <summary>Reads the full slice row, including the extra bits of a tall MPEG-2 sequence.</summary>
    /// <param name="bits">The start of the slice data.</param>
    /// <param name="marker">The position in the start code.</param>
    /// <param name="sequence">The active sequence geometry.</param>
    /// <returns>The zero-based row.</returns>
    /// <exception cref="InvalidDataException">The extended slice position exceeds seven bits.</exception>
    internal static int ReadRow(scoped ref MostSignificantBitReader bits, byte marker, MpegVideoSequence sequence)
    {
        var row = marker - 1;
        if (sequence.Mpeg2 && sequence.Height > ExtendedHeight)
        {
            if (row >= (1 << PositionBits))
            {
                throw new InvalidDataException("The slice start code exceeds the extended MPEG-2 slice row range.");
            }

            row += (int)bits.Read(ExtensionBits) << PositionBits;
        }

        return row;
    }

    /// <summary>Reads an address increment including escapes and permitted MPEG-1 stuffing.</summary>
    /// <param name="bits">The slice position at the address.</param>
    /// <param name="mpeg2">Whether MPEG-2 prohibits address stuffing.</param>
    /// <param name="address">The previous macroblock address.</param>
    /// <param name="limit">The first address outside the current slice's range.</param>
    /// <param name="cancellationToken">Cancels while skipping address stuffing.</param>
    /// <returns>The next coded macroblock address.</returns>
    /// <exception cref="InvalidDataException">The address is truncated or exceeds the coded range.</exception>
    internal static int ReadAddress(scoped ref MostSignificantBitReader bits, bool mpeg2, int address, int limit, CancellationToken cancellationToken)
    {
        for (var code = bits.Peek(AddressBits); code == Escape || (!mpeg2 && code == Stuffing); code = bits.Peek(AddressBits))
        {
            cancellationToken.ThrowIfCancellationRequested();
            bits.Skip(AddressBits);
            if (code != Escape)
            {
                continue;
            }

            address += EscapeIncrement;
            if (address >= limit)
            {
                throw new InvalidDataException("An MPEG macroblock address exceeds the slice range.");
            }
        }

        address += 1 + MpegVideoVariableLengthCode.Read(ref bits, MpegVideoVariableLengthCodeTables.Increment);
        if (address >= limit)
        {
            throw new InvalidDataException("An MPEG macroblock address exceeds the slice range.");
        }

        return address;
    }

    /// <summary>Checks whether the next coded macroblock overlaps one already covered, or leaves a gap that this slice may not leave.</summary>
    /// <param name="next">The address of the next coded macroblock.</param>
    /// <param name="covered">The next address that has not been reconstructed.</param>
    /// <param name="address">The address of the previous coded macroblock in the slice.</param>
    /// <param name="rowStart">The address of the first macroblock of the slice's row.</param>
    /// <param name="predicted">Whether the picture can have skipped macroblocks.</param>
    /// <returns><see langword="true"/> when the order of the addresses is not allowed.</returns>
    internal static bool IsOutOfOrder(int next, int covered, int address, int rowStart, bool predicted) =>
        next < covered || (next != covered && (address < rowStart || !predicted));
}
