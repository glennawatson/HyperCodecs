// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using HyperCodecs.Bits;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Writes one intra transform block using the default MPEG run and level table.</summary>
internal static class MpegVideoIntraCoefficients
{
    /// <summary>The number of DC size entries in the Annex B tables.</summary>
    internal const int DifferenceSizes = 12;

    /// <summary>The size of the direct lookup for runs up to thirty-one.</summary>
    internal const int RunCodeCount = 32 << RunBits;

    /// <summary>The unsigned midpoint removed before transforming the component samples.</summary>
    internal const int Center = 1 << (VideoFrame.ByteSampleBits - 1);

    /// <summary>The number of positions and small levels representable in a run and level code.</summary>
    private const int RunBits = 6;

    /// <summary>The level bits in an MPEG-2 escaped coefficient.</summary>
    private const int ExtendedLevelBits = 12;

    /// <summary>The largest escaped level permitted in an MPEG-2 block.</summary>
    private const int LargestExtendedLevel = (1 << (ExtendedLevelBits - 1)) - 1;

    /// <summary>The largest escaped level permitted in an MPEG-1 block.</summary>
    private const int LargestOriginalLevel = byte.MaxValue;

    /// <summary>Writes the constant-coefficient difference followed by the remaining coefficients and end code.</summary>
    /// <param name="bits">The output slice.</param>
    /// <param name="values">The quantized, centered coefficients in frequency order.</param>
    /// <param name="predictor">The previous absolute constant coefficient of this component.</param>
    /// <param name="luminance">Whether this is a luminance block.</param>
    /// <param name="extendedLevels">Whether H.262 level escapes are available.</param>
    /// <param name="maps">The tables shared by the frame's blocks.</param>
    internal static void Write(
        scoped ref MostSignificantBitWriter bits,
        scoped ReadOnlySpan<int> values,
        ref int predictor,
        bool luminance,
        bool extendedLevels,
        scoped MpegVideoIntraWriteMaps maps)
    {
        WriteDifference(ref bits, values[0] + Center, ref predictor, luminance ? maps.Luma : maps.Chroma);
        WriteRuns(ref bits, values, maps.Runs, extendedLevels);
    }

    /// <summary>Writes the signed difference of the block's constant coefficient.</summary>
    /// <param name="bits">The output slice.</param>
    /// <param name="coefficient">The uncentered quantized constant coefficient.</param>
    /// <param name="predictor">The previous uncentered coefficient.</param>
    /// <param name="codes">The codebook for the difference's bit width.</param>
    private static void WriteDifference(scoped ref MostSignificantBitWriter bits, int coefficient, ref int predictor, scoped ReadOnlySpan<uint> codes)
    {
        var difference = coefficient - predictor;
        predictor = coefficient;
        if (difference == 0)
        {
            MpegVideoVariableLengthCode.Write(ref bits, codes[0]);
            return;
        }

        var size = BitOperations.Log2((uint)Math.Abs(difference)) + 1;
        MpegVideoVariableLengthCode.Write(ref bits, codes[size]);
        var payload = difference < 0 ? difference - 1 : difference;
        bits.Write((uint)payload & ((1U << size) - 1), size);
    }

    /// <summary>Writes nonzero coefficients in zigzag order using the default table.</summary>
    /// <param name="bits">The output slice.</param>
    /// <param name="values">The quantized coefficients.</param>
    /// <param name="codes">The direct run and level lookup.</param>
    /// <param name="extendedLevels">Whether the stream uses MPEG-2 escape codes.</param>
    private static void WriteRuns(scoped ref MostSignificantBitWriter bits, scoped ReadOnlySpan<int> values, scoped ReadOnlySpan<uint> codes, bool extendedLevels)
    {
        var limit = extendedLevels ? LargestExtendedLevel : LargestOriginalLevel;
        var run = 0;
        foreach (var index in JpegDiscreteCosineTransformOrder.Zigzag[1..])
        {
            var level = values[index];
            if (level == 0)
            {
                run++;
                continue;
            }

            WriteRun(ref bits, run, Math.Clamp(level, -limit, limit), codes, extendedLevels);
            run = 0;
        }

        MpegVideoVariableLengthCode.Write(ref bits, codes[0]);
    }

    /// <summary>Writes a direct run and level code or its explicit escape.</summary>
    /// <param name="bits">The output slice.</param>
    /// <param name="run">The number of coefficients skipped before this one.</param>
    /// <param name="level">The nonzero quantized coefficient.</param>
    /// <param name="codes">The direct run and level lookup.</param>
    /// <param name="extendedLevels">Whether the stream uses MPEG-2 escape codes.</param>
    private static void WriteRun(scoped ref MostSignificantBitWriter bits, int run, int level, scoped ReadOnlySpan<uint> codes, bool extendedLevels)
    {
        const int Escape = 1 << RunBits;
        const int MaximumDirectLevel = Escape - 1;
        var magnitude = Math.Abs(level);
        var index = (run << RunBits) | magnitude;
        if (magnitude <= MaximumDirectLevel && index < codes.Length && codes[index] != 0)
        {
            MpegVideoVariableLengthCode.Write(ref bits, codes[index]);
            bits.Write(level < 0 ? 1U : 0U, 1);
            return;
        }

        MpegVideoVariableLengthCode.Write(ref bits, codes[Escape]);
        bits.Write((uint)run, RunBits);
        if (extendedLevels)
        {
            bits.Write((uint)level & ((1U << ExtendedLevelBits) - 1), ExtendedLevelBits);
        }
        else
        {
            WriteOriginalLevel(ref bits, level);
        }
    }

    /// <summary>Writes the short or extended representation of an MPEG-1 escape level.</summary>
    /// <param name="bits">The output slice.</param>
    /// <param name="level">The signed coefficient to write.</param>
    private static void WriteOriginalLevel(scoped ref MostSignificantBitWriter bits, int level)
    {
        const int MaximumShortLevel = sbyte.MaxValue;
        const uint NegativeExtension = 1U << (VideoFrame.ByteSampleBits - 1);
        if (level is < -MaximumShortLevel or > MaximumShortLevel)
        {
            bits.Write(level < 0 ? NegativeExtension : 0, VideoFrame.ByteSampleBits);
        }

        bits.Write((byte)level, VideoFrame.ByteSampleBits);
    }
}
