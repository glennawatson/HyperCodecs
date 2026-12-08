// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Video.Mpeg4;

/// <summary>Turns the levels of a block into transform coefficients (ISO/IEC 14496-2 section 7.4.4).</summary>
internal static class Mpeg4Dequantiser
{
    /// <summary>The bits the matrix products of an intra block are shifted right by.</summary>
    private const int IntraShift = 4;

    /// <summary>The bits the matrix products of an inter block are shifted right by.</summary>
    private const int InterShift = 5;

    /// <summary>The index of the last coefficient of a block, which the mismatch control may change.</summary>
    private const int LastCoefficient = Mpeg4Constants.BlockLength - 1;

    /// <summary>Dequantises an intra block, whose first level is its constant coefficient.</summary>
    /// <param name="block">The block in raster order.</param>
    /// <param name="quantiser">The quantiser.</param>
    /// <param name="constantScale">What the constant coefficient level is multiplied by.</param>
    /// <param name="matrix">The intra quantisation matrix in raster order, or empty for H.263 quantisation.</param>
    internal static void Intra(scoped Span<int> block, int quantiser, int constantScale, scoped ReadOnlySpan<byte> matrix)
    {
        block[0] *= constantScale;
        if (matrix.IsEmpty)
        {
            ScaleH263(block, quantiser, 1);
            return;
        }

        var sum = block[0] - 1;
        var doubled = quantiser << 1;
        for (var index = 1; index < block.Length; index++)
        {
            var level = block[index];
            if (level == 0)
            {
                continue;
            }

            var scaled = Saturate(Math.Sign(level) * ((Math.Abs(level) * doubled * matrix[index]) >> IntraShift));
            block[index] = scaled;
            sum += scaled;
        }

        block[LastCoefficient] ^= sum & 1;
    }

    /// <summary>Dequantises an inter block that uses matrices; an H.263 inter block is scaled as it is read.</summary>
    /// <param name="block">The block in raster order.</param>
    /// <param name="quantiser">The quantiser.</param>
    /// <param name="matrix">The inter quantisation matrix in raster order.</param>
    internal static void InterMatrix(scoped Span<int> block, int quantiser, scoped ReadOnlySpan<byte> matrix)
    {
        var sum = -1;
        var doubled = quantiser << 1;
        for (var index = 0; index < block.Length; index++)
        {
            var level = block[index];
            if (level == 0)
            {
                continue;
            }

            var magnitude = (((Math.Abs(level) << 1) + 1) * doubled * matrix[index]) >> InterShift;
            var scaled = Saturate(Math.Sign(level) * magnitude);
            block[index] = scaled;
            sum += scaled;
        }

        block[LastCoefficient] ^= sum & 1;
    }

    /// <summary>Scales the detail levels of an intra block with the H.263 method.</summary>
    /// <param name="block">The block in raster order.</param>
    /// <param name="quantiser">The quantiser.</param>
    /// <param name="first">The index of the first level to scale.</param>
    private static void ScaleH263(scoped Span<int> block, int quantiser, int first)
    {
        var scaling = Mpeg4Scaling.ForQuantiser(quantiser);
        for (var index = first; index < block.Length; index++)
        {
            var level = block[index];
            if (level != 0)
            {
                block[index] = Saturate(level < 0 ? (level * scaling.Multiplier) - scaling.Addend : (level * scaling.Multiplier) + scaling.Addend);
            }
        }
    }

    /// <summary>Limits a coefficient to the range the transform accepts.</summary>
    /// <param name="value">The coefficient.</param>
    /// <returns>The limited coefficient.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Saturate(int value) => Math.Clamp(value, Mpeg4Constants.MinimumCoefficient, Mpeg4Constants.MaximumCoefficient);
}
