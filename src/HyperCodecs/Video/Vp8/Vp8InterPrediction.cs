// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Webp;

namespace HyperCodecs.Video.Vp8;

/// <summary>Builds luma and chroma predictions from one or more VP8 motion vectors.</summary>
internal static class Vp8InterPrediction
{
    /// <summary>The VP8 version with integer-only chroma motion compensation.</summary>
    private const int FullPixelVersion = 3;

    /// <summary>The sample edge length of a predicted subblock.</summary>
    private const int Subblock = Vp8Coefficients.Edge;

    /// <summary>The prediction subblocks along the luma macroblock edge.</summary>
    private const int LumaBlocks = Vp8Modes.BlocksPerEdge;

    /// <summary>The prediction subblocks along the chroma macroblock edge.</summary>
    private const int ChromaBlocks = LumaBlocks >> 1;

    /// <summary>Predicts all three planes for a macroblock sharing one motion vector.</summary>
    /// <param name="source">The reference samples.</param>
    /// <param name="target">The reconstruction destination.</param>
    /// <param name="luma">The luma block or intra probability selector.</param>
    /// <param name="motion">The retained motion reference and selected vector.</param>
    /// <param name="version">The coded VP8 feature version.</param>
    internal static void Whole(scoped Vp8Planes source, scoped Vp8Planes target, Vp8Block luma, Vp8MotionVector motion, int version)
    {
        var bicubic = version == 0;
        Vp8Interpolate.Predict(source.Luma, target.Luma, luma, motion, bicubic);
        var chroma = ChromaBlock(target, luma);
        var vector = ChromaVector(motion, motion, motion, motion, version);
        PredictChroma(source, target, chroma, vector, bicubic);
    }

    /// <summary>Predicts independently coded luma blocks and the four averaged chroma vectors.</summary>
    /// <param name="source">The reference samples.</param>
    /// <param name="target">The reconstruction destination.</param>
    /// <param name="luma">The luma block or intra probability selector.</param>
    /// <param name="vectors">The per-subblock vectors in raster order.</param>
    /// <param name="version">The coded VP8 feature version.</param>
    internal static void Split(scoped Vp8Planes source, scoped Vp8Planes target, Vp8Block luma, ReadOnlySpan<Vp8MotionVector> vectors, int version)
    {
        var bicubic = version == 0;
        for (var y = 0; y < LumaBlocks; y++)
        {
            for (var x = 0; x < LumaBlocks; x++)
            {
                var block = new Vp8Block(luma.X + (x * Subblock), luma.Y + (y * Subblock), Subblock, luma.Stride);
                Vp8Interpolate.Predict(source.Luma, target.Luma, block, vectors[(y * LumaBlocks) + x], bicubic);
            }
        }

        SplitChroma(source, target, ChromaBlock(target, luma), vectors, version, bicubic);
    }

    /// <summary>Combines groups of luma vectors to predict each chroma subblock.</summary>
    /// <param name="source">The reference samples.</param>
    /// <param name="target">The reconstruction destination.</param>
    /// <param name="chroma">The chroma block or intra probability selector.</param>
    /// <param name="vectors">The per-subblock vectors in raster order.</param>
    /// <param name="version">The coded VP8 feature version.</param>
    /// <param name="bicubic">Whether to use the six-tap interpolation instead of the bilinear kernel.</param>
    private static void SplitChroma(scoped Vp8Planes source, scoped Vp8Planes target, Vp8Block chroma, ReadOnlySpan<Vp8MotionVector> vectors, int version, bool bicubic)
    {
        for (var y = 0; y < ChromaBlocks; y++)
        {
            for (var x = 0; x < ChromaBlocks; x++)
            {
                var block = new Vp8Block(chroma.X + (x * Subblock), chroma.Y + (y * Subblock), Subblock, chroma.Stride);
                var index = ((y * LumaBlocks) + x) << 1;
                var vector = ChromaVector(vectors[index], vectors[index + 1], vectors[index + LumaBlocks], vectors[index + LumaBlocks + 1], version);
                PredictChroma(source, target, block, vector, bicubic);
            }
        }
    }

    /// <summary>Applies one vector to both chroma planes.</summary>
    /// <param name="source">The reference samples.</param>
    /// <param name="target">The reconstruction destination.</param>
    /// <param name="block">The current reconstruction rectangle and plane stride.</param>
    /// <param name="motion">The retained motion reference and selected vector.</param>
    /// <param name="bicubic">Whether to use the six-tap interpolation instead of the bilinear kernel.</param>
    private static void PredictChroma(scoped Vp8Planes source, scoped Vp8Planes target, Vp8Block block, Vp8MotionVector motion, bool bicubic)
    {
        Vp8Interpolate.Predict(source.ChromaBlue, target.ChromaBlue, block, motion, bicubic);
        Vp8Interpolate.Predict(source.ChromaRed, target.ChromaRed, block, motion, bicubic);
    }

    /// <summary>Maps the luma rectangle to the corresponding 4:2:0 chroma rectangle.</summary>
    /// <param name="planes">The padded luma and chroma reconstruction planes.</param>
    /// <param name="luma">The luma block or intra probability selector.</param>
    /// <returns>The matching block in the subsampled chroma plane.</returns>
    private static Vp8Block ChromaBlock(scoped Vp8Planes planes, Vp8Block luma) =>
        new(luma.X >> 1, luma.Y >> 1, luma.Edge >> 1, planes.ChromaStride);

    /// <summary>Converts four luma vectors to one rounded chroma vector.</summary>
    /// <param name="upperLeftVector">The upper left subblock vector.</param>
    /// <param name="upperRightVector">The upper right subblock vector.</param>
    /// <param name="lowerLeftVector">The lower left subblock vector.</param>
    /// <param name="lowerRightVector">The lower right subblock vector.</param>
    /// <param name="version">The coded VP8 feature version.</param>
    /// <returns>The rounded chroma vector in eighth samples.</returns>
    private static Vp8MotionVector ChromaVector(Vp8MotionVector upperLeftVector, Vp8MotionVector upperRightVector, Vp8MotionVector lowerLeftVector, Vp8MotionVector lowerRightVector, int version)
    {
        var x = Average(upperLeftVector.X + upperRightVector.X + lowerLeftVector.X + lowerRightVector.X);
        var y = Average(upperLeftVector.Y + upperRightVector.Y + lowerLeftVector.Y + lowerRightVector.Y);
        return version == FullPixelVersion ? new(x & ~Vp8MotionVector.FractionMask, y & ~Vp8MotionVector.FractionMask) : new(x, y);
    }

    /// <summary>Rounds the luma vector sum to the corresponding chroma component.</summary>
    /// <param name="sum">The sum of four luma motion components.</param>
    /// <returns>The rounded motion component in the chroma grid.</returns>
    private static int Average(int sum)
    {
        const int shift = Vp8MotionVector.FractionBits;
        const int rounding = 1 << (shift - 1);
        return sum >= 0 ? (sum + rounding) >> shift : -((-sum + rounding) >> shift);
    }
}
