// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Avif;

/// <summary>Validates transform sizes and zero transform coefficients for one monochrome square block.</summary>
internal static class Av1ZeroResidual
{
    /// <summary>The minimum transform size.</summary>
    private const int MinimumTransformSize = 4;

    /// <summary>The maximum transform size.</summary>
    private const int MaximumTransformSize = 64;

    /// <summary>The per-context count of transform sizes in the coefficient cumulative distribution table.</summary>
    private const int TransformSizeCount = 5;

    /// <summary>The count of zero-coefficient contexts that lack nonzero neighbours.</summary>
    private const int ZeroContexts = 2;

    /// <summary>The first coefficient probability bucket's largest quantizer index.</summary>
    private const int LowQuantizer = 20;

    /// <summary>The second coefficient probability bucket's largest quantizer index.</summary>
    private const int MediumQuantizer = 60;

    /// <summary>The third coefficient probability bucket's largest quantizer index.</summary>
    private const int HighQuantizer = 120;

    /// <summary>Gets the first two entries for each transform size and quantizer from Default_Txb_Skip_Cdf.</summary>
    private static ReadOnlySpan<ushort> AllZeroProbabilities =>
    [
        0x7C69, 0x1704, 0x7B3C, 0x060D, 0x7505, 0x150F, 0x4600, 0x071A, 0x18A4, 0x0075,
        0x76A3, 0x1D92, 0x7C26, 0x072C, 0x7C9D, 0x2847, 0x6866, 0x0415, 0x67D8, 0x00BC,
        0x73AE, 0x236C, 0x7CD5, 0x0C9E, 0x7E6B, 0x29C4, 0x77CD, 0x0EF8, 0x6F9D, 0x0C6F,
        0x6907, 0x1A49, 0x7C9F, 0x07FC, 0x7EFE, 0x20EE, 0x7BB7, 0x0808, 0x7B33, 0x20F1,
    ];

    /// <summary>Gets the neighbour-free 8-pixel transform depth cumulative distribution.</summary>
    private static ReadOnlySpan<ushort> Transform8DepthCumulativeDistribution => [0x4E00, Av1SymbolReader.Scale];

    /// <summary>Gets the neighbour-free 16-pixel transform depth cumulative distribution.</summary>
    private static ReadOnlySpan<ushort> Transform16DepthCumulativeDistribution => [0x2FF0, 0x75DC, Av1SymbolReader.Scale];

    /// <summary>Gets the neighbour-free 32-pixel transform depth cumulative distribution.</summary>
    private static ReadOnlySpan<ushort> Transform32DepthCumulativeDistribution => [0x32BA, 0x3B4C, Av1SymbolReader.Scale];

    /// <summary>Gets the neighbour-free 64-pixel transform depth cumulative distribution.</summary>
    private static ReadOnlySpan<ushort> Transform64DepthCumulativeDistribution => [0x1696, 0x2CD3, Av1SymbolReader.Scale];

    /// <summary>Reads transform depth even for a skipped intra block, then validates every coded residual.</summary>
    /// <param name="symbols">The arithmetic reader positioned after the mode and palette syntax.</param>
    /// <param name="frame">The frame quantizer and transform size policy.</param>
    /// <param name="paddedSize">The visible block extent rounded to the AV1 mode grid.</param>
    /// <param name="blockSize">The square prediction block size.</param>
    /// <param name="skip">True if no residual symbols follow the transform size.</param>
    /// <exception cref="NotSupportedException">A transform block contains nonzero coefficients.</exception>
    internal static void Check(ref Av1SymbolReader symbols, Av1StillFrame frame, ImageSize paddedSize, int blockSize, bool skip)
    {
        var transformSize = ReadTransformSize(ref symbols, frame, blockSize);
        if (skip)
        {
            return;
        }

        var quantizerContext = GetQuantizerContext(frame.BaseQuantizer);
        var transformIndex = BitOperations.Log2((uint)transformSize) - BitOperations.Log2((uint)MinimumTransformSize);
        var offset = (((quantizerContext * TransformSizeCount) + transformIndex) * ZeroContexts) + (transformSize == blockSize ? 0 : 1);
        var cumulativeDistribution = new Av1BinaryCumulativeDistribution(AllZeroProbabilities[offset]);
        var horizontal = (paddedSize.Width + transformSize - 1) / transformSize;
        var vertical = (paddedSize.Height + transformSize - 1) / transformSize;
        var transformCount = horizontal * vertical;
        for (var index = 0; index < transformCount; index++)
        {
            if (symbols.ReadAdaptiveBit(ref cumulativeDistribution) == 0)
            {
                throw new NotSupportedException("AVIF decoding does not support nonzero AV1 transform coefficients.");
            }
        }
    }

    /// <summary>Reads the single block's square transform size.</summary>
    /// <param name="symbols">The arithmetic bit reader.</param>
    /// <param name="frame">The quantizer and transform mode.</param>
    /// <param name="blockSize">The square prediction block size.</param>
    /// <returns>The transform dimension in pixels.</returns>
    private static int ReadTransformSize(ref Av1SymbolReader symbols, Av1StillFrame frame, int blockSize)
    {
        if (frame.BaseQuantizer == 0)
        {
            return MinimumTransformSize;
        }

        var maximum = Math.Min(blockSize, MaximumTransformSize);
        var depth = frame.SelectTransformSize ? ReadDepth(ref symbols, maximum) : 0;
        return maximum >> depth;
    }

    /// <summary>Reads the transform depth using the context with no above or left neighbour.</summary>
    /// <param name="symbols">The arithmetic bit reader.</param>
    /// <param name="size">The maximum transform size.</param>
    /// <returns>The number of times the transform size is halved.</returns>
    private static int ReadDepth(ref Av1SymbolReader symbols, int size)
    {
        const int Transform8 = 8;
        const int Transform16 = 16;
        const int Transform32 = 32;
        return size switch
        {
            Transform8 => symbols.Read(Transform8DepthCumulativeDistribution),
            Transform16 => symbols.Read(Transform16DepthCumulativeDistribution),
            Transform32 => symbols.Read(Transform32DepthCumulativeDistribution),
            _ => symbols.Read(Transform64DepthCumulativeDistribution),
        };
    }

    /// <summary>Maps a base quantizer to its default coefficient probability bucket.</summary>
    /// <param name="quantizer">The AV1 base quantizer index.</param>
    /// <returns>The coefficient probability bucket.</returns>
    private static int GetQuantizerContext(int quantizer)
    {
        const int High = 2;
        const int Highest = 3;
        return quantizer switch
        {
            <= LowQuantizer => 0,
            <= MediumQuantizer => 1,
            <= HighQuantizer => High,
            _ => Highest,
        };
    }
}
