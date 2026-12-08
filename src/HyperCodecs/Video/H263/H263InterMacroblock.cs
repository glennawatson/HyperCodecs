// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Video.H263;

/// <summary>Writes one baseline inter macroblock and completes its reference reconstruction.</summary>
internal static class H263InterMacroblock
{
    /// <summary>The number of blocks in one 4:2:0 macroblock.</summary>
    private const int Blocks = H263ResidualBlocks.TotalBlocks;

    /// <summary>The first four-vector entry in the Table 8 chroma codebook.</summary>
    private const int FourVectorOffset = (int)H263MacroblockMode.InterWithFourVectors << H263PictureCodes.ChromaBlocks;

    /// <summary>The first one-vector entry with a quantizer update in Table 8.</summary>
    private const int OneVectorQuantizerOffset = 1 << H263PictureCodes.ChromaBlocks;

    /// <summary>Transforms the prediction error, writes the macroblock and reconstructs the coded residual.</summary>
    /// <param name="writer">The writer at the coded macroblock flag.</param>
    /// <param name="prediction">The macroblock and its selected prediction.</param>
    /// <param name="factors">The unit transform weights for inter coefficients.</param>
    /// <returns>Whether a coded macroblock was written rather than a skip flag.</returns>
    [SkipLocalsInit]
    internal static bool Write(scoped ref MostSignificantBitWriter writer, in H263MacroblockPrediction prediction, scoped ReadOnlySpan<float> factors)
    {
        const int BlockSize = JpegDiscreteCosineTransformOrder.Coefficients;

        // Absent blocks set their final position to -1 and never read the coefficient storage.
        Span<int> levels = stackalloc int[Blocks * BlockSize];
        Span<int> finalPositions = stackalloc int[Blocks];
        var blockMask = 0;
        var quantization = prediction.Quantization;
        var chromaQuantizer = quantization.Chroma;
        for (var index = 0; index < Blocks; index++)
        {
            var source = H263BlockRegion.Locate(prediction.Source, prediction.Position, index);
            var target = H263BlockRegion.Locate(prediction.Reconstruction, prediction.Position, index);
            var block = levels.Slice(index * BlockSize, BlockSize);
            var quantizer = index < H263ResidualBlocks.LumaBlocks ? quantization.Luma : chromaQuantizer;
            var last = Transform(source, target, factors, quantizer, block, quantization.UsesModifiedQuantization);
            finalPositions[index] = last;
            blockMask = (blockMask << 1) | (last < 0 ? 0 : 1);
        }

        if (blockMask == 0 && prediction.CanSkipWithoutResidual)
        {
            writer.Write(1, 1);
            return false;
        }

        WriteHeader(ref writer, prediction, blockMask);
        for (var index = 0; index < Blocks; index++)
        {
            var last = finalPositions[index];
            if (last >= 0)
            {
                var block = levels.Slice(index * BlockSize, BlockSize);
                H263CoefficientWriter.WriteInter(ref writer, block, last, prediction.UsesAlternativeInterCodes);
                var quantizer = index < H263ResidualBlocks.LumaBlocks ? quantization.Luma : chromaQuantizer;
                H263Reconstruction.Write(H263BlockRegion.Locate(prediction.Reconstruction, prediction.Position, index), block, quantizer, intra: false, last);
            }
        }

        return true;
    }

    /// <summary>Writes the inter block patterns and differential motion vector.</summary>
    /// <param name="writer">The picture writer.</param>
    /// <param name="prediction">The selected displacement and its predictor.</param>
    /// <param name="blockMask">The nonempty blocks in coding order.</param>
    private static void WriteHeader(scoped ref MostSignificantBitWriter writer, in H263MacroblockPrediction prediction, int blockMask)
    {
        var quantization = prediction.Quantization;
        var chromaPattern = blockMask & H263PictureCodes.ChromaMask;
        var chroma = chromaPattern + InterCodeOffset(prediction.FourVectorCoding.HasValue, quantization.HasUpdate);
        var lumaPattern = blockMask >> H263PictureCodes.ChromaBlocks;
        var luma = prediction.UsesAlternativeInterCodes && chromaPattern == H263PictureCodes.ChromaMask ? lumaPattern : H263PictureCodes.LumaMask - lumaPattern;
        writer.Write(0, 1);
        writer.Write(H263PictureCodes.PredictedBlockCodes[chroma], H263PictureCodes.PredictedBlockLengths[chroma]);
        writer.Write(H263PictureCodes.LumaPatternCodes[luma], H263PictureCodes.LumaPatternLengths[luma]);
        if (quantization.HasUpdate)
        {
            H263ModifiedQuantization.WriteChange(ref writer, quantization.PreviousLuma, quantization.Luma);
        }

        WriteVector(ref writer, prediction.Vector, prediction.Predictor, prediction.UsesExtendedVectors);
        if (prediction.FourVectorCoding is not { } four)
        {
            return;
        }

        WriteVector(ref writer, four.Vectors.TopRight, four.Predictors.TopRight, prediction.UsesExtendedVectors);
        WriteVector(ref writer, four.Vectors.BottomLeft, four.Predictors.BottomLeft, prediction.UsesExtendedVectors);
        WriteVector(ref writer, four.Vectors.BottomRight, four.Predictors.BottomRight, prediction.UsesExtendedVectors);
    }

    /// <summary>Gets the first Table 8 entry for the selected inter macroblock mode.</summary>
    /// <param name="fourVectors">Whether the macroblock carries four motion vectors.</param>
    /// <param name="updatesQuantizer">Whether the macroblock changes the quantizer.</param>
    /// <returns>The index to add to the chroma pattern.</returns>
    private static int InterCodeOffset(bool fourVectors, bool updatesQuantizer)
    {
        if (updatesQuantizer)
        {
            return fourVectors ? H263PictureCodes.FourVectorsWithQuantizerOffset : OneVectorQuantizerOffset;
        }

        return fourVectors ? FourVectorOffset : 0;
    }

    /// <summary>Writes one vector difference using the table selected by the picture header.</summary>
    /// <param name="writer">The picture bit writer.</param>
    /// <param name="vector">The selected displacement.</param>
    /// <param name="predictor">The matching predictor.</param>
    /// <param name="usesExtendedVectors">Whether to use the Annex D extended code table.</param>
    private static void WriteVector(scoped ref MostSignificantBitWriter writer, H263MotionVector vector, H263MotionVector predictor, bool usesExtendedVectors)
    {
        if (usesExtendedVectors)
        {
            H263ExtendedMotionCodes.Write(ref writer, vector, predictor);
            return;
        }

        H263Motion.WriteVector(ref writer, vector, predictor);
    }

    /// <summary>Transforms signed differences and returns the last coded coefficient, or -1 for an empty block.</summary>
    /// <param name="source">The original sample block.</param>
    /// <param name="target">The predicted sample block.</param>
    /// <param name="factors">The unit transform weights.</param>
    /// <param name="quantizer">The macroblock quantizer.</param>
    /// <param name="levels">Receives quantized levels when any are needed.</param>
    /// <param name="modifiedQuantization">Whether Annex T may use extended levels.</param>
    /// <returns>The final nonzero position in zigzag order, or -1.</returns>
    [SkipLocalsInit]
    private static int Transform(
        H263BlockRegion source,
        H263BlockRegion target,
        ReadOnlySpan<float> factors,
        int quantizer,
        Span<int> levels,
        bool modifiedQuantization)
    {
        const int Side = JpegDiscreteCosineTransformOrder.Side;
        Span<float> samples = stackalloc float[JpegDiscreteCosineTransformOrder.Coefficients];
        var nonzero = 0;
        for (var row = 0; row < Side; row++)
        {
            var original = source.Plane.AsSpan(source.Offset + (row * source.Stride), Side);
            var predicted = target.Plane.AsSpan(target.Offset + (row * target.Stride), Side);
            var output = samples.Slice(row * Side, Side);
            for (var column = 0; column < Side; column++)
            {
                var difference = original[column] - predicted[column];
                output[column] = difference;
                nonzero |= difference;
            }
        }

        if (nonzero == 0)
        {
            return -1;
        }

        JpegForwardDiscreteCosineTransform.Transform(samples, factors, levels);
        return H263QuantizedBlock.Quantize(levels, quantizer, 0, modifiedQuantization);
    }
}
