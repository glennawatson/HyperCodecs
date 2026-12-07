// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Video.H263;

/// <summary>Reads and writes Annex I macroblocks in coefficient prediction order.</summary>
internal static class H263AdvancedIntraBlocks
{
    /// <summary>The number of natural-order coefficients in a block.</summary>
    private const int CoefficientsPerBlock = JpegDctOrder.Coefficients;

    /// <summary>The number of transform blocks in a macroblock.</summary>
    private const int BlocksPerMacroblock = H263ResidualBlocks.TotalBlocks;

    /// <summary>The magnitude of the most negative Annex T escape level.</summary>
    private const int ExtendedNegativeMagnitude = 1_024;

    /// <summary>Reads and reconstructs all six blocks, including blocks without coded residuals.</summary>
    /// <param name="bits">The reader at the first coefficient event.</param>
    /// <param name="frame">The picture receiving reconstructed blocks.</param>
    /// <param name="position">The macroblock position.</param>
    /// <param name="macroblock">The block flags and coefficient prediction direction.</param>
    /// <param name="lumaQuantizer">The luma quantizer.</param>
    /// <param name="modifiedQuantization">Whether the picture also uses Annex T.</param>
    /// <param name="history">The already reconstructed coefficient edges.</param>
    internal static void Read(
        scoped ref MsbBitReader bits,
        VideoFrame frame,
        H263MacroblockPosition position,
        H263Macroblock macroblock,
        int lumaQuantizer,
        bool modifiedQuantization,
        H263IntraHistory history)
    {
        Span<int> coefficients = stackalloc int[CoefficientsPerBlock];
        var chromaQuantizer = modifiedQuantization ? H263ModifiedQuantization.GetChromaQuantizer(lumaQuantizer) : lumaQuantizer;
        for (var block = 0; block < H263ResidualBlocks.TotalBlocks; block++)
        {
            coefficients.Clear();
            if ((macroblock.BlockMask & (1 << (H263ResidualBlocks.TotalBlocks - 1 - block))) != 0)
            {
                var quantizer = block < H263ResidualBlocks.LumaBlocks ? lumaQuantizer : chromaQuantizer;
                H263Coefficients.ReadAdvancedIntra(ref bits, coefficients, quantizer, macroblock.IntraPrediction, modifiedQuantization);
            }

            history.AddPrediction(coefficients, position.Column, block, macroblock.IntraPrediction);
            history.CompleteBlock(coefficients, position.Column, block);
            var destination = H263BlockRegion.Locate(frame, position, block);
            VideoDctBlock.WriteIntra(coefficients, destination.Plane.AsSpan(destination.Offset), destination.Stride);
        }
    }

    /// <summary>Writes an intra macroblock and retains its reconstructed edges for prediction.</summary>
    /// <param name="writer">The picture bit writer.</param>
    /// <param name="picture">The source and optional reconstruction surfaces and the prediction mode.</param>
    /// <param name="position">The macroblock position.</param>
    /// <param name="quantization">The component quantizers and update for the macroblock.</param>
    /// <param name="factors">The forward transform factors, unscaled for the constant coefficient.</param>
    /// <param name="history">The already reconstructed edges.</param>
    [SkipLocalsInit]
    internal static void Write(
        scoped ref MsbBitWriter writer,
        in H263PictureToEncode picture,
        H263MacroblockPosition position,
        H263MacroblockQuantization quantization,
        scoped ReadOnlySpan<float> factors,
        H263IntraHistory history)
    {
        Span<int> levels = stackalloc int[BlocksPerMacroblock * CoefficientsPerBlock];
        Span<int> finalPositions = stackalloc int[BlocksPerMacroblock];
        Span<int> prediction = stackalloc int[CoefficientsPerBlock];
        var scan = H263AdvancedIntraCodes.GetScan(picture.IntraPrediction);
        var chromaQuantizer = quantization.Chroma;
        var codedBlocks = 0;
        for (var blockIndex = 0; blockIndex < BlocksPerMacroblock; blockIndex++)
        {
            var blockLevels = levels.Slice(blockIndex * CoefficientsPerBlock, CoefficientsPerBlock);
            H263IntraMacroblock.TransformSamples(H263BlockRegion.Locate(picture.Source, position, blockIndex), factors, blockLevels);
            prediction.Clear();
            history.AddPrediction(prediction, position.Column, blockIndex, picture.IntraPrediction);
            var quantizer = blockIndex < H263ResidualBlocks.LumaBlocks ? quantization.Luma : chromaQuantizer;
            var finalPosition = Quantize(blockLevels, prediction, scan, quantizer, quantization.UsesModifiedQuantization);
            finalPositions[blockIndex] = finalPosition;
            codedBlocks = (codedBlocks << 1) | (finalPosition < 0 ? 0 : 1);
            history.CompleteBlock(prediction, position.Column, blockIndex);
            if (picture.Reconstruction is not { } reconstruction)
            {
                continue;
            }

            var destination = H263BlockRegion.Locate(reconstruction, position, blockIndex);
            VideoDctBlock.WriteIntra(prediction, destination.Plane.AsSpan(destination.Offset), destination.Stride);
        }

        H263IntraMacroblock.WriteHeader(ref writer, codedBlocks, quantization, picture.IntraPrediction);
        for (var blockIndex = 0; blockIndex < BlocksPerMacroblock; blockIndex++)
        {
            if (finalPositions[blockIndex] < 0)
            {
                continue;
            }

            H263CoefficientWriter.WriteAdvancedIntra(ref writer, levels.Slice(blockIndex * CoefficientsPerBlock, CoefficientsPerBlock), scan, finalPositions[blockIndex]);
        }
    }

    /// <summary>Rounds the residual to the nearest legal level and adds it back for reconstruction.</summary>
    /// <param name="levels">The forward transform coefficients, replaced with the coded levels.</param>
    /// <param name="prediction">The prediction, updated with the decoded residual.</param>
    /// <param name="scan">The scan order for the selected predictor.</param>
    /// <param name="quantizer">The component's quantizer.</param>
    /// <param name="modifiedQuantization">Whether to use Annex T's level limits.</param>
    /// <returns>The final nonzero position in scan order, or -1 if all levels are zero.</returns>
    private static int Quantize(Span<int> levels, Span<int> prediction, ReadOnlySpan<byte> scan, int quantizer, bool modifiedQuantization)
    {
        var step = quantizer << 1;
        var minimum = -sbyte.MaxValue;
        var maximum = (int)sbyte.MaxValue;
        if (modifiedQuantization)
        {
            var reconstructionLimit = (H263ModifiedQuantization.ReconstructionLimit - 1) / step;
            var supportsExtendedLevel = quantizer < H263ModifiedQuantization.ExtendedLevelQuantizerLimit;
            minimum = -Math.Min(reconstructionLimit, supportsExtendedLevel ? ExtendedNegativeMagnitude : sbyte.MaxValue);
            maximum = Math.Min(reconstructionLimit, supportsExtendedLevel ? ExtendedNegativeMagnitude - 1 : sbyte.MaxValue);
        }

        var last = -1;
        for (var scanIndex = 0; scanIndex < scan.Length; scanIndex++)
        {
            var coefficientIndex = scan[scanIndex];
            var residual = levels[coefficientIndex] - prediction[coefficientIndex];
            var level = Math.Clamp((residual + (residual < 0 ? -quantizer : quantizer)) / step, minimum, maximum);
            levels[coefficientIndex] = level;
            prediction[coefficientIndex] += level * step;
            last = level == 0 ? last : scanIndex;
        }

        return last;
    }
}
