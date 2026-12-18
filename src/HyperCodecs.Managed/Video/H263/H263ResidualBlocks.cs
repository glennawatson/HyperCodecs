// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Video.H263;

/// <summary>Reconstructs the four luma and two chroma blocks of one H.263 macroblock.</summary>
internal static class H263ResidualBlocks
{
    /// <summary>The total blocks in a 4:2:0 macroblock.</summary>
    internal const int TotalBlocks = 6;

    /// <summary>The number of luma blocks preceding the two chroma blocks.</summary>
    internal const int LumaBlocks = 4;

    /// <summary>The reusable storage for the coefficients and final positions of one deferred inter macroblock.</summary>
    internal const int DeferredStorage = TotalBlocks * (JpegDiscreteCosineTransformOrder.Coefficients + 1);

    /// <summary>Reconstructs intra blocks or adds coded residuals to an existing prediction.</summary>
    /// <param name="bits">The coded coefficients for this macroblock.</param>
    /// <param name="frame">The picture being reconstructed.</param>
    /// <param name="position">The current macroblock position.</param>
    /// <param name="macroblock">The prediction mode and coded block flags.</param>
    /// <param name="quantizer">The macroblock quantizer.</param>
    /// <param name="options">The picture's quantization, inter table and escape modes.</param>
    internal static void Read(
        scoped ref MostSignificantBitReader bits,
        VideoFrame frame,
        H263MacroblockPosition position,
        H263Macroblock macroblock,
        int quantizer,
        in H263ExtendedOptions options)
    {
        Span<int> coefficients = stackalloc int[JpegDiscreteCosineTransformOrder.Coefficients];
        var intra = macroblock.IsIntra;
        var chromaQuantizer = options.UsesModifiedQuantization ? H263ModifiedQuantization.GetChromaQuantizer(quantizer) : quantizer;
        for (var index = 0; index < TotalBlocks; index++)
        {
            var coded = (macroblock.BlockMask & (1 << (TotalBlocks - 1 - index))) != 0;
            if (!intra && !coded)
            {
                continue;
            }

            coefficients.Clear();
            if (intra)
            {
                coefficients[0] = H263Coefficients.ReadConstant(ref bits);
            }

            var componentQuantizer = index < LumaBlocks ? quantizer : chromaQuantizer;
            var last = coded ? ReadCoefficients(ref bits, coefficients, componentQuantizer, intra, options) : 0;
            Render(frame, position, index, coefficients, intra, last);
        }
    }

    /// <summary>Reads inter residuals ahead of the prediction that they will update.</summary>
    /// <param name="bits">The first inter residual code.</param>
    /// <param name="storage">The reusable macroblock coefficient storage.</param>
    /// <param name="blockMask">The flags for the coded blocks.</param>
    /// <param name="quantizer">The macroblock's luma quantizer.</param>
    /// <param name="options">The coding and chroma quantizer modes.</param>
    internal static void ReadDeferredInter(scoped ref MostSignificantBitReader bits, scoped Span<int> storage, int blockMask, int quantizer, in H263ExtendedOptions options)
    {
        var chromaQuantizer = options.UsesModifiedQuantization ? H263ModifiedQuantization.GetChromaQuantizer(quantizer) : quantizer;
        for (var index = 0; index < TotalBlocks; index++)
        {
            if ((blockMask & (1 << (TotalBlocks - 1 - index))) == 0)
            {
                continue;
            }

            var coefficients = storage.Slice(TotalBlocks + (index * JpegDiscreteCosineTransformOrder.Coefficients), JpegDiscreteCosineTransformOrder.Coefficients);
            coefficients.Clear();
            var componentQuantizer = index < LumaBlocks ? quantizer : chromaQuantizer;
            storage[index] = ReadCoefficients(ref bits, coefficients, componentQuantizer, false, options);
        }
    }

    /// <summary>Adds buffered residuals to an inter macroblock after its prediction is available.</summary>
    /// <param name="frame">The picture holding the newly predicted samples.</param>
    /// <param name="position">The macroblock position.</param>
    /// <param name="storage">The coefficient blocks and final positions.</param>
    /// <param name="blockMask">The flags for the buffered blocks.</param>
    internal static void RenderDeferredInter(VideoFrame frame, H263MacroblockPosition position, scoped Span<int> storage, int blockMask)
    {
        for (var index = 0; index < TotalBlocks; index++)
        {
            if ((blockMask & (1 << (TotalBlocks - 1 - index))) == 0)
            {
                continue;
            }

            var coefficients = storage.Slice(TotalBlocks + (index * JpegDiscreteCosineTransformOrder.Coefficients), JpegDiscreteCosineTransformOrder.Coefficients);
            Render(frame, position, index, coefficients, false, storage[index]);
        }
    }

    /// <summary>Reads the coded part of an ordinary intra or inter transform block.</summary>
    /// <param name="bits">The reader at the coefficient events.</param>
    /// <param name="coefficients">The block receiving decoded coefficients.</param>
    /// <param name="quantizer">The component quantizer.</param>
    /// <param name="intra">Whether the block has a separately coded constant coefficient.</param>
    /// <param name="options">The picture's quantization, inter table and escape modes.</param>
    /// <returns>The last nonzero position in zigzag order.</returns>
    private static int ReadCoefficients(scoped ref MostSignificantBitReader bits, scoped Span<int> coefficients, int quantizer, bool intra, in H263ExtendedOptions options)
    {
        var first = intra ? 1 : 0;
        if (options.SorensonVersion == H263SorensonVersion.Version1)
        {
            return H263Coefficients.ReadSorenson(ref bits, coefficients, quantizer, first);
        }

        return !intra && options.UsesAlternativeInterCodes
            ? H263Coefficients.ReadAlternativeInter(ref bits, coefficients, quantizer, options.UsesModifiedQuantization)
            : H263Coefficients.Read(ref bits, coefficients, quantizer, first, options.UsesModifiedQuantization);
    }

    /// <summary>Writes one inverse transform block into its destination plane.</summary>
    /// <param name="frame">The picture being reconstructed.</param>
    /// <param name="position">The current macroblock position.</param>
    /// <param name="index">The block index in the macroblock.</param>
    /// <param name="coefficients">The dequantized coefficients.</param>
    /// <param name="intra">Whether the transform writes a block rather than adding a residual.</param>
    /// <param name="last">The last coded coefficient position in zigzag order.</param>
    private static void Render(VideoFrame frame, H263MacroblockPosition position, int index, Span<int> coefficients, bool intra, int last)
    {
        var (plane, offset, stride) = H263BlockRegion.Locate(frame, position, index);
        var block = plane.AsSpan(offset);
        if (intra)
        {
            VideoDiscreteCosineTransformBlock.WriteIntra(coefficients, block, stride);
        }
        else if (last == 0)
        {
            JpegInverseDiscreteCosineTransform.AddConstant(coefficients[0], block, stride);
        }
        else
        {
            VideoDiscreteCosineTransformBlock.AddResidual(coefficients, block, stride);
        }
    }
}
