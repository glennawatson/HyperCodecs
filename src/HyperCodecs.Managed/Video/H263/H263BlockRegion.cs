// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Video.H263;

/// <summary>A transform block's extent within a packed H.263 picture plane.</summary>
/// <param name="Plane">The packed samples of the selected component.</param>
/// <param name="Offset">The offset of the first sample of the block.</param>
/// <param name="Stride">The number of samples from one row to the next.</param>
internal readonly record struct H263BlockRegion(byte[] Plane, int Offset, int Stride)
{
    /// <summary>The number of luma blocks in one macroblock.</summary>
    private const int LumaBlocks = 4;

    /// <summary>The number of luma transform blocks across a macroblock.</summary>
    private const int BlocksAcross = 2;

    /// <summary>Locates one transform block in its packed plane.</summary>
    /// <param name="frame">The source or destination picture.</param>
    /// <param name="position">The macroblock position.</param>
    /// <param name="index">The block index in coding order.</param>
    /// <returns>The plane and location of the block.</returns>
    internal static H263BlockRegion Locate(VideoFrame frame, H263MacroblockPosition position, int index)
    {
        var luma = index < LumaBlocks;
        var stride = luma ? frame.Width : frame.ChromaWidth;
        var plane = index switch
        {
            < LumaBlocks => frame.Y,
            LumaBlocks => frame.U,
            _ => frame.V,
        };
        var side = luma ? H263Format.MacroblockSide : JpegDiscreteCosineTransformOrder.Side;
        var left = (position.Column * side) + (luma ? (index % BlocksAcross) * JpegDiscreteCosineTransformOrder.Side : 0);
        var top = (position.Row * side) + (luma ? (index / BlocksAcross) * JpegDiscreteCosineTransformOrder.Side : 0);
        return new(plane, (top * stride) + left, stride);
    }
}
