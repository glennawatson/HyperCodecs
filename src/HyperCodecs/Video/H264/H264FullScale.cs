// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.H264;

/// <summary>The level scale factors of clause 8.5.9 of ITU-T H.264: the scaling lists of a picture parameter set combined with the normalisation of the transform.</summary>
[DebuggerDisplay("H264FullScale")]
internal sealed class H264FullScale
{
    /// <summary>The quantiser values that share a row of normalisation factors.</summary>
    internal const int QuantiserCycle = 6;

    /// <summary>The count two: a double weight, a doubling step, or a shift or distance of two.</summary>
    private const int Twice = 2;

    /// <summary>The count three: a triple weight, or a shift or distance of three.</summary>
    private const int Thrice = 3;

    /// <summary>The samples of a 4x4 block.</summary>
    private const int Samples4x4 = 16;

    /// <summary>The samples of an 8x8 block.</summary>
    private const int Samples8x8 = 64;

    /// <summary>The width of a 4x4 block.</summary>
    private const int Side4x4 = 4;

    /// <summary>The width of an 8x8 block.</summary>
    private const int Side8x8 = 8;

    /// <summary>The number of scaling lists of each size.</summary>
    private const int ListCount = 6;

    /// <summary>The normalisation factors a quantiser remainder has for 4x4 blocks.</summary>
    private const int KindsOf4x4 = 3;

    /// <summary>The normalisation factors a quantiser remainder has for 8x8 blocks.</summary>
    private const int KindsOf8x8 = 6;

    /// <summary>The mask that keeps a position modulo 4.</summary>
    private const int Quarter = 3;

    /// <summary>The position modulo 4 of the middle of an 8x8 block's frequency range.</summary>
    private const int HalfStep = 2;

    /// <summary>The index of the fourth normalisation factor of an 8x8 block.</summary>
    private const int FourthKind = 4;

    /// <summary>The index of the fifth normalisation factor of an 8x8 block.</summary>
    private const int FifthKind = 5;

    /// <summary>The scaling matrices of 4x4 blocks, the zig-zag order of a list put into raster order.</summary>
    private readonly int[][] _scale4x4 = new int[ListCount * QuantiserCycle][];

    /// <summary>The scaling matrices of 8x8 blocks, the zig-zag order of a list put into raster order.</summary>
    private readonly int[][] _scale8x8 = new int[ListCount * QuantiserCycle][];

    /// <summary>Initializes a new instance of the <see cref="H264FullScale"/> class.</summary>
    /// <param name="lists">The scaling lists.</param>
    internal H264FullScale(H264ScalingLists lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        for (var list = 0; list < ListCount; list++)
        {
            for (var remainder = 0; remainder < QuantiserCycle; remainder++)
            {
                _scale4x4[(list * QuantiserCycle) + remainder] = Make4x4(lists.Lists4x4[list], remainder);
                _scale8x8[(list * QuantiserCycle) + remainder] = Make8x8(lists.Lists8x8[list], remainder);
            }
        }
    }

    /// <summary>Gets the level scale factors of 4x4 blocks.</summary>
    /// <param name="list">The scaling list: 0 to 2 for the intra Y, first chroma and second chroma lists, 3 to 5 for the inter ones.</param>
    /// <param name="remainder">The quantiser modulo 6.</param>
    /// <returns>The 16 factors in raster order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ReadOnlySpan<int> For4x4(int list, int remainder) => _scale4x4[(list * QuantiserCycle) + remainder];

    /// <summary>Gets the level scale factors of 8x8 blocks.</summary>
    /// <param name="list">The scaling list, in the order intra Y, inter Y, intra first chroma, inter first chroma, intra second chroma, inter second chroma.</param>
    /// <param name="remainder">The quantiser modulo 6.</param>
    /// <returns>The 64 factors in raster order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ReadOnlySpan<int> For8x8(int list, int remainder) => _scale8x8[(list * QuantiserCycle) + remainder];

    /// <summary>Gets the normalisation factor of a position of a 4x4 block.</summary>
    /// <param name="remainder">The quantiser modulo 6.</param>
    /// <param name="row">The row.</param>
    /// <param name="column">The column.</param>
    /// <returns>The factor.</returns>
    private static int Normalise4x4(int remainder, int row, int column)
    {
        ReadOnlySpan<byte> factors = [0x0A, 0x10, 0x0D, 0x0B, 0x12, 0x0E, 0x0D, 0x14, 0x10, 0x0E, 0x17, 0x12, 0x10, 0x19, 0x14, 0x12, 0x1D, 0x17];
        var baseIndex = remainder * KindsOf4x4;
        if (((row | column) & 1) == 0)
        {
            return factors[baseIndex];
        }

        return (row & column & 1) == 1 ? factors[baseIndex + 1] : factors[baseIndex + Twice];
    }

    /// <summary>Gets the normalisation factor of a position of an 8x8 block.</summary>
    /// <param name="remainder">The quantiser modulo 6.</param>
    /// <param name="row">The row.</param>
    /// <param name="column">The column.</param>
    /// <returns>The factor.</returns>
    private static int Normalise8x8(int remainder, int row, int column)
    {
        ReadOnlySpan<byte> factors =
        [
            0x14, 0x12, 0x20, 0x13, 0x19, 0x18, 0x16, 0x13, 0x23, 0x15, 0x1C, 0x1A, 0x1A, 0x17, 0x2A, 0x18, 0x21, 0x1F,
            0x1C, 0x19, 0x2D, 0x1A, 0x23, 0x21, 0x20, 0x1C, 0x33, 0x1E, 0x28, 0x26, 0x24, 0x20, 0x3A, 0x22, 0x2E, 0x2B,
        ];
        return factors[(remainder * KindsOf8x8) + Kind8x8(row, column)];
    }

    /// <summary>Tells which of the six normalisation factors of an 8x8 block applies to a position.</summary>
    /// <param name="row">The row.</param>
    /// <param name="column">The column.</param>
    /// <returns>The index of the factor, from 0 to 5.</returns>
    private static int Kind8x8(int row, int column)
    {
        var rowQuarter = row & Quarter;
        var columnQuarter = column & Quarter;
        var bothOdd = (row & column & 1) == 1;
        if (rowQuarter == 0 && columnQuarter == 0)
        {
            return 0;
        }

        if (bothOdd)
        {
            return 1;
        }

        if (rowQuarter == HalfStep && columnQuarter == HalfStep)
        {
            return HalfStep;
        }

        if (((row | column) & 1) == 1 && (rowQuarter == 0 || columnQuarter == 0))
        {
            return Thrice;
        }

        return rowQuarter + columnQuarter == HalfStep ? FourthKind : FifthKind;
    }

    /// <summary>Makes the scaling matrix of a 4x4 block for a quantiser remainder.</summary>
    /// <param name="list">The scaling list in zig-zag order.</param>
    /// <param name="remainder">The quantiser modulo 6.</param>
    /// <returns>The level scale factors in raster order.</returns>
    private static int[] Make4x4(byte[] list, int remainder)
    {
        var scale = new int[Samples4x4];
        var zigzag = H264Tables.ZigZag4x4;
        for (var index = 0; index < Samples4x4; index++)
        {
            var position = zigzag[index];
            scale[position] = list[index] * Normalise4x4(remainder, position / Side4x4, position % Side4x4);
        }

        return scale;
    }

    /// <summary>Makes the scaling matrix of an 8x8 block for a quantiser remainder.</summary>
    /// <param name="list">The scaling list in zig-zag order.</param>
    /// <param name="remainder">The quantiser modulo 6.</param>
    /// <returns>The level scale factors in raster order.</returns>
    private static int[] Make8x8(byte[] list, int remainder)
    {
        var scale = new int[Samples8x8];
        var zigzag = H264Tables.ZigZag8x8;
        for (var index = 0; index < Samples8x8; index++)
        {
            var position = zigzag[index];
            scale[position] = list[index] * Normalise8x8(remainder, position / Side8x8, position % Side8x8);
        }

        return scale;
    }
}
