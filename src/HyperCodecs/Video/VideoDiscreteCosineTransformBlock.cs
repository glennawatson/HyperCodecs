// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Video;

/// <summary>Reconstructs eight-bit video blocks from already dequantized 8-by-8 DCT coefficients.</summary>
internal static class VideoDiscreteCosineTransformBlock
{
    /// <summary>The coefficient shift that cancels the shared transform's unsigned level shift.</summary>
    private const int ConstantCoefficientBias = (1 << (VideoFrame.ByteSampleBits - 1)) * JpegDiscreteCosineTransformOrder.Side;

    /// <summary>Gets unit weights for coefficients that the video decoder has already dequantized.</summary>
    private static ReadOnlySpan<ushort> Dequantized =>
    [
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
    ];

    /// <summary>Writes an intra block without JPEG's sample level shift.</summary>
    /// <param name="values">The dequantized coefficients. The constant coefficient is adjusted in place.</param>
    /// <param name="destination">The plane starting at the block's first pixel.</param>
    /// <param name="stride">The distance between output rows in bytes.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void WriteIntra(Span<int> values, Span<byte> destination, int stride)
    {
        values[0] -= ConstantCoefficientBias;
        JpegInverseDiscreteCosineTransform.Write(values, Dequantized, destination, stride, VideoFrame.ByteSampleBits);
    }

    /// <summary>Adds an inter block's residual to its prediction.</summary>
    /// <param name="values">The dequantized signed coefficients.</param>
    /// <param name="destination">The predicted plane starting at the block's first pixel.</param>
    /// <param name="stride">The distance between output rows in bytes.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void AddResidual(ReadOnlySpan<int> values, Span<byte> destination, int stride) =>
        JpegInverseDiscreteCosineTransform.Add(values, Dequantized, destination, stride);
}
