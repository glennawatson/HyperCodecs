// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.ScreenVideo;

/// <summary>What the format byte and the header fields of a Screen Video version 2 block say about its data.</summary>
/// <param name="IsHybrid">Whether pixels are 15-bit colours and palette indices, rather than 24-bit colours.</param>
/// <param name="HasDifference">Whether the data covers only some lines of the block, the rest being taken from the key picture.</param>
/// <param name="PrimeColumn">The column of the key block whose data primes the inflater.</param>
/// <param name="PrimeRow">The row of the key block whose data primes the inflater.</param>
/// <param name="IsPrimed">Whether the inflater is primed with the data of a key block.</param>
/// <param name="StartLine">The first line of the block the data covers, counted from the bottom.</param>
/// <param name="Lines">The number of lines the data covers.</param>
/// <param name="DataOffset">The bytes of the block before the compressed data.</param>
internal readonly record struct ScreenVideoBlockFormat(
    bool IsHybrid,
    bool HasDifference,
    int PrimeColumn,
    int PrimeRow,
    bool IsPrimed,
    int StartLine,
    int Lines,
    int DataOffset)
{
    /// <summary>The bits of the colour depth field above the three flag bits.</summary>
    private const int DepthShift = 3;

    /// <summary>The mask of the colour depth field.</summary>
    private const int DepthMask = 3;

    /// <summary>The colour depth value of 24-bit colour.</summary>
    private const int TrueColorDepth = 0;

    /// <summary>The colour depth value of the 15 and 7-bit hybrid colour space.</summary>
    private const int HybridDepth = 2;

    /// <summary>The flag that says the data covers only some lines.</summary>
    private const int DifferenceFlag = 4;

    /// <summary>The flag that says the block was compressed with an explicit priming block.</summary>
    private const int PrimeCurrentFlag = 2;

    /// <summary>The flag that says the key block at the same position primes the inflater.</summary>
    private const int PrimePreviousFlag = 1;

    /// <summary>The bytes of the two numbers that follow the format byte for a diff or an explicit priming block.</summary>
    private const int PairBytes = 2;

    /// <summary>Reads the format byte and the fields that follow it.</summary>
    /// <param name="payload">The block's bytes after its size, starting with the format byte.</param>
    /// <param name="block">Where the block lies.</param>
    /// <param name="header">The picture's sizes.</param>
    /// <returns>The format.</returns>
    /// <exception cref="InvalidDataException">The format is not valid for the block.</exception>
    internal static ScreenVideoBlockFormat Read(ReadOnlySpan<byte> payload, in ScreenVideoBlock block, in ScreenVideoHeader header)
    {
        var reader = new ScreenVideoReader(payload, 0);
        var flags = reader.Take(1)[0];
        var depth = (flags >> DepthShift) & DepthMask;
        if (depth is not (TrueColorDepth or HybridDepth))
        {
            throw new InvalidDataException("A Screen Video block has an unknown colour depth.");
        }

        var offset = 1;
        var startLine = 0;
        var lines = block.Height;
        if ((flags & DifferenceFlag) != 0)
        {
            var pair = reader.Take(PairBytes);
            startLine = pair[0];
            lines = pair[1];
            offset += PairBytes;
            if (startLine + lines > block.Height)
            {
                throw new InvalidDataException("A Screen Video block's changed lines run past the block.");
            }
        }

        var primeColumn = block.Column;
        var primeRow = block.Row;
        if ((flags & PrimeCurrentFlag) != 0)
        {
            var pair = reader.Take(PairBytes);
            primeColumn = pair[0];
            primeRow = pair[1];
            offset += PairBytes;
            if (primeColumn >= header.Columns || primeRow >= header.Rows)
            {
                throw new InvalidDataException("A Screen Video block names a priming block outside the grid.");
            }
        }

        var isPrimed = (flags & (PrimeCurrentFlag | PrimePreviousFlag)) != 0;
        return new(depth == HybridDepth, (flags & DifferenceFlag) != 0, primeColumn, primeRow, isPrimed, startLine, lines, offset);
    }
}
