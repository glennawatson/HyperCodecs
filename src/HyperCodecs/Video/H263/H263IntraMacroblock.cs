// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Video.H263;

/// <summary>Quantizes and writes one baseline H.263 macroblock in intra mode.</summary>
internal static class H263IntraMacroblock
{
    /// <summary>The number of blocks in one 4:2:0 macroblock.</summary>
    private const int Blocks = H263ResidualBlocks.TotalBlocks;

    /// <summary>The largest independently coded intra sample.</summary>
    private const int MaximumIntraSample = byte.MaxValue - 1;

    /// <summary>Transforms and writes the baseline macroblock.</summary>
    /// <param name="writer">The picture bit writer.</param>
    /// <param name="frame">The packed source picture.</param>
    /// <param name="reconstruction">The optional destination for the decoded reference samples.</param>
    /// <param name="position">The current macroblock position.</param>
    /// <param name="quantization">The component quantizers and update for this macroblock.</param>
    /// <param name="factors">The forward transform factors.</param>
    [SkipLocalsInit]
    internal static void Write(
        scoped ref MostSignificantBitWriter writer,
        VideoFrame frame,
        VideoFrame? reconstruction,
        H263MacroblockPosition position,
        H263MacroblockQuantization quantization,
        scoped ReadOnlySpan<float> factors)
    {
        const int BlockSize = JpegDiscreteCosineTransformOrder.Coefficients;

        // Each forward transform and last-position assignment overwrites one complete block.
        Span<int> coefficients = stackalloc int[Blocks * BlockSize];
        Span<int> finalPositions = stackalloc int[Blocks];
        var codedBlocks = 0;
        var chromaQuantizer = quantization.Chroma;
        for (var index = 0; index < Blocks; index++)
        {
            var region = H263BlockRegion.Locate(frame, position, index);
            var block = coefficients.Slice(index * BlockSize, BlockSize);
            var quantizer = index < H263ResidualBlocks.LumaBlocks ? quantization.Luma : chromaQuantizer;
            var last = Transform(region, factors, quantizer, block, quantization.UsesModifiedQuantization);
            finalPositions[index] = last;
            codedBlocks = (codedBlocks << 1) | (last == 0 ? 0 : 1);
        }

        WriteHeader(ref writer, codedBlocks, quantization, H263IntraPrediction.Disabled);
        for (var index = 0; index < Blocks; index++)
        {
            var block = coefficients.Slice(index * BlockSize, BlockSize);
            H263CoefficientWriter.WriteIntra(ref writer, block, finalPositions[index]);
            if (reconstruction is not null)
            {
                var quantizer = index < H263ResidualBlocks.LumaBlocks ? quantization.Luma : chromaQuantizer;
                H263Reconstruction.Write(H263BlockRegion.Locate(reconstruction, position, index), block, quantizer, intra: true, finalPositions[index]);
            }
        }
    }

    /// <summary>Transforms an intra block without subtracting the sample midpoint.</summary>
    /// <param name="region">The planar input block.</param>
    /// <param name="factors">The forward transform factors.</param>
    /// <param name="coefficients">The output coefficients in natural order.</param>
    [SkipLocalsInit]
    internal static void TransformSamples(H263BlockRegion region, ReadOnlySpan<float> factors, Span<int> coefficients)
    {
        const int Side = JpegDiscreteCosineTransformOrder.Side;
        Span<float> samples = stackalloc float[JpegDiscreteCosineTransformOrder.Coefficients];
        var (plane, offset, stride) = region;
        for (var row = 0; row < Side; row++)
        {
            var source = plane.AsSpan(offset + (row * stride), Side);
            var output = samples.Slice(row * Side, Side);
            for (var column = 0; column < Side; column++)
            {
                output[column] = source[column];
            }
        }

        JpegForwardDiscreteCosineTransform.Transform(samples, factors, coefficients);
    }

    /// <summary>Writes the intra macroblock mode, block flags and quantizer update.</summary>
    /// <param name="writer">The picture bit writer.</param>
    /// <param name="codedBlocks">The coded block pattern in wire order.</param>
    /// <param name="quantization">The current and previous luma quantizers.</param>
    /// <param name="intraPrediction">The Annex I prediction mode, if enabled.</param>
    internal static void WriteHeader(scoped ref MostSignificantBitWriter writer, int codedBlocks, H263MacroblockQuantization quantization, H263IntraPrediction intraPrediction)
    {
        const int IntraWithQuantizerOffset = 1 << H263PictureCodes.ChromaBlocks;
        var chromaCode = (codedBlocks & H263PictureCodes.ChromaMask) + (quantization.HasUpdate ? IntraWithQuantizerOffset : 0);
        writer.Write(H263PictureCodes.IntraBlockCodes[chromaCode], H263PictureCodes.IntraBlockLengths[chromaCode]);
        if (intraPrediction != H263IntraPrediction.Disabled)
        {
            H263AdvancedIntraCodes.WritePrediction(ref writer, intraPrediction);
        }

        var luma = codedBlocks >> H263PictureCodes.ChromaBlocks;
        writer.Write(H263PictureCodes.LumaPatternCodes[luma], H263PictureCodes.LumaPatternLengths[luma]);
        if (quantization.HasUpdate)
        {
            H263ModifiedQuantization.WriteChange(ref writer, quantization.PreviousLuma, quantization.Luma);
        }
    }

    /// <summary>Converts planar samples to a constant value and quantized nonconstant levels.</summary>
    /// <param name="region">The planar input block.</param>
    /// <param name="factors">The forward transform factors.</param>
    /// <param name="quantizer">The component's quantizer.</param>
    /// <param name="levels">The output coefficients in natural order.</param>
    /// <param name="modifiedQuantization">Whether Annex T may use extended levels.</param>
    /// <returns>The final nonzero coefficient position in zigzag order.</returns>
    private static int Transform(H263BlockRegion region, ReadOnlySpan<float> factors, int quantizer, Span<int> levels, bool modifiedQuantization)
    {
        TransformSamples(region, factors, levels);
        levels[0] = Math.Clamp(levels[0], 1, MaximumIntraSample);
        return Math.Max(0, H263QuantizedBlock.Quantize(levels, quantizer, 1, modifiedQuantization));
    }
}
