// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg;
using HyperCodecs.Video.MpegVideo;

namespace HyperCodecs.Video.Mpeg4;

/// <summary>The coefficient scan orders of ISO/IEC 14496-2 Figures 7-9 to 7-11 and the rule that picks one for a block.</summary>
internal static class Mpeg4ScanOrders
{
    /// <summary>Gets the alternate horizontal scan, which an intra block uses when it predicts its coefficients from the block above.</summary>
    internal static ReadOnlySpan<byte> AlternateHorizontal =>
    [
        0x00, 0x01, 0x02, 0x03, 0x08, 0x09, 0x10, 0x11,
        0x0A, 0x0B, 0x04, 0x05, 0x06, 0x07, 0x0F, 0x0E,
        0x0D, 0x0C, 0x13, 0x12, 0x18, 0x19, 0x20, 0x21,
        0x1A, 0x1B, 0x14, 0x15, 0x16, 0x17, 0x1C, 0x1D,
        0x1E, 0x1F, 0x22, 0x23, 0x28, 0x29, 0x30, 0x31,
        0x2A, 0x2B, 0x24, 0x25, 0x26, 0x27, 0x2C, 0x2D,
        0x2E, 0x2F, 0x32, 0x33, 0x38, 0x39, 0x3A, 0x3B,
        0x34, 0x35, 0x36, 0x37, 0x3C, 0x3D, 0x3E, 0x3F,
    ];

    /// <summary>Picks the scan for a block.</summary>
    /// <param name="alternateVerticalScan">Whether the picture asked for the alternate vertical scan.</param>
    /// <param name="predictsDetailCoefficients">Whether the block predicts its first row or column from a neighbour.</param>
    /// <param name="predictsFromAbove">Whether that neighbour is the block above rather than the block to the left.</param>
    /// <returns>The scan, from scan position to raster position.</returns>
    internal static ReadOnlySpan<byte> Select(bool alternateVerticalScan, bool predictsDetailCoefficients, bool predictsFromAbove)
    {
        if (predictsDetailCoefficients && !predictsFromAbove)
        {
            return MpegVideoCoefficients.Alternate;
        }

        if (predictsDetailCoefficients && !alternateVerticalScan)
        {
            return AlternateHorizontal;
        }

        return alternateVerticalScan ? MpegVideoCoefficients.Alternate : JpegDiscreteCosineTransformOrder.Zigzag;
    }
}
