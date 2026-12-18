// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Writes a dequantized MPEG DCT block onto its frame or field lattice.</summary>
internal static class MpegVideoBlockPixels
{
    /// <summary>Adds a residual block to its prediction in a macroblock-padded plane.</summary>
    /// <param name="values">The signed residual coefficients.</param>
    /// <param name="destination">The existing prediction plane.</param>
    /// <param name="bounds">The plane geometry and the first output sample.</param>
    /// <param name="rowStep">The spacing between rows, accounting for field DCT.</param>
    internal static void Add(ReadOnlySpan<int> values, Span<byte> destination, in MpegVideoBlockBounds bounds, int rowStep)
    {
        var offset = (bounds.Top * bounds.Width) + bounds.Left;
        VideoDiscreteCosineTransformBlock.AddResidual(values, destination[offset..], bounds.Width * rowStep);
    }

    /// <summary>Reconstructs a complete block in its macroblock-padded destination plane.</summary>
    /// <param name="values">The mutable MPEG coefficients before IDCT.</param>
    /// <param name="destination">The packed plane samples.</param>
    /// <param name="bounds">The plane geometry and the first output sample.</param>
    /// <param name="rowStep">The spacing between rows, accounting for field DCT.</param>
    internal static void Write(Span<int> values, Span<byte> destination, in MpegVideoBlockBounds bounds, int rowStep)
    {
        var offset = (bounds.Top * bounds.Width) + bounds.Left;
        VideoDiscreteCosineTransformBlock.WriteIntra(values, destination[offset..], bounds.Width * rowStep);
    }
}
