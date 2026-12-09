// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Gathers the planar raster samples of one macroblock as specified by H.264 §§7.3.5 and 8.3.4.</summary>
internal static class H264PulseCodeModulationBlock
{
    /// <summary>The combined number of luma, Cb and Cr samples in one macroblock.</summary>
    internal const int Size = LumaSamples + (H264Layout.Components * ChromaSamples);

    /// <summary>The number of luma samples in one macroblock.</summary>
    private const int LumaSamples = H264Layout.MacroblockLuma * H264Layout.MacroblockLuma;

    /// <summary>The number of samples of each chroma plane in one macroblock.</summary>
    private const int ChromaSamples = H264Layout.MacroblockChroma * H264Layout.MacroblockChroma;

    /// <summary>Copies luma, Cb then Cr in the macroblock's raster order.</summary>
    /// <param name="luma">The visible luma plane.</param>
    /// <param name="blue">The visible Cb plane.</param>
    /// <param name="red">The visible Cr plane.</param>
    /// <param name="size">The visible luma dimensions.</param>
    /// <param name="column">The macroblock column.</param>
    /// <param name="row">The macroblock row.</param>
    /// <param name="output">Receives the raw sample bytes.</param>
    internal static void Gather(
        ReadOnlySpan<byte> luma,
        ReadOnlySpan<byte> blue,
        ReadOnlySpan<byte> red,
        H264PulseCodeModulationGeometry size,
        int column,
        int row,
        Span<byte> output)
    {
        var lumaX = column * H264Layout.MacroblockLuma;
        CopyPlane(luma[lumaX..], size.Width, size.Height, lumaX, row * H264Layout.MacroblockLuma, H264Layout.MacroblockLuma, output);

        var chromaX = column * H264Layout.MacroblockChroma;
        var chromaY = row * H264Layout.MacroblockChroma;
        var chromaWidth = size.Width / H264PulseCodeModulationGeometry.CropUnit;
        var chromaHeight = size.Height / H264PulseCodeModulationGeometry.CropUnit;
        CopyPlane(blue[chromaX..], chromaWidth, chromaHeight, chromaX, chromaY, H264Layout.MacroblockChroma, output[LumaSamples..]);
        CopyPlane(red[chromaX..], chromaWidth, chromaHeight, chromaX, chromaY, H264Layout.MacroblockChroma, output[(LumaSamples + ChromaSamples)..]);
    }

    /// <summary>Copies a block from one plane, repeating samples beyond the right or bottom edge.</summary>
    /// <param name="source">The plane starting at the block's column.</param>
    /// <param name="width">The source stride and width in samples.</param>
    /// <param name="height">The source height in samples.</param>
    /// <param name="x">The block's first sample column.</param>
    /// <param name="y">The block's first sample row.</param>
    /// <param name="side">The block's width and height.</param>
    /// <param name="output">Receives the sample bytes, one row at a time.</param>
    private static void CopyPlane(ReadOnlySpan<byte> source, int width, int height, int x, int y, int side, Span<byte> output)
    {
        if (x + side <= width && y + side <= height)
        {
            CopyWholeBlock(source[(y * width)..], width, side, output);
            return;
        }

        var visible = Math.Min(width - x, side);
        for (var row = 0; row < side; row++)
        {
            var sourceRow = source.Slice(Math.Min(y + row, height - 1) * width, visible);
            var outputRow = output.Slice(row * side, side);
            sourceRow.CopyTo(outputRow);
            outputRow[visible..].Fill(sourceRow[^1]);
        }
    }

    /// <summary>Copies the rows of an interior block without boundary extension.</summary>
    /// <param name="source">The plane starting at the block's first sample.</param>
    /// <param name="stride">The distance between rows of the source plane.</param>
    /// <param name="side">The block's width and height.</param>
    /// <param name="output">Receives the tightly packed block.</param>
    private static void CopyWholeBlock(ReadOnlySpan<byte> source, int stride, int side, Span<byte> output)
    {
        for (var row = 0; row < side; row++)
        {
            source.Slice(row * stride, side).CopyTo(output[(row * side)..]);
        }
    }
}
