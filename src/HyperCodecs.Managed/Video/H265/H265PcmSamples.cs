// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>Writes 8-bit PCM samples in the luma, Cb, Cr order of clause 7.3.8.7.</summary>
internal static class H265PcmSamples
{
    /// <summary>Copies a coding unit, extending the last valid row or column under the conformance window.</summary>
    /// <param name="frame">The source planes.</param>
    /// <param name="block">The luma coordinates of the unit.</param>
    /// <param name="destination">The unit's contiguous sample storage, without its CABAC prefix.</param>
    /// <param name="lumaBytes">The byte count of the unit's luma plane.</param>
    internal static void CopyBlock(VideoFrame frame, BlockRect block, Span<byte> destination, int lumaBytes)
    {
        const int Factor = H265PcmLayout.ChromaFactor;
        var chromaSide = block.Width / Factor;
        var chromaBytes = chromaSide * (block.Height / Factor);
        BlockRect chroma = new(block.X / Factor, block.Y / Factor, chromaSide, block.Height / Factor);
        CopyPlane(frame.Y, frame.Width, frame.Height, block, destination[..lumaBytes]);
        CopyPlane(frame.U, frame.ChromaWidth, frame.ChromaHeight, chroma, destination.Slice(lumaBytes, chromaBytes));
        CopyPlane(frame.V, frame.ChromaWidth, frame.ChromaHeight, chroma, destination[(lumaBytes + chromaBytes)..]);
    }

    /// <summary>Copies a block from a raster plane, with edge handling outside the common path.</summary>
    /// <param name="source">The tightly packed source plane.</param>
    /// <param name="width">The source width in samples.</param>
    /// <param name="height">The source height in samples.</param>
    /// <param name="block">The region of the plane to copy.</param>
    /// <param name="destination">The tightly packed block.</param>
    private static void CopyPlane(ReadOnlySpan<byte> source, int width, int height, BlockRect block, Span<byte> destination)
    {
        if (block.X <= width - block.Width && block.Y <= height - block.Height)
        {
            var start = (block.Y * width) + block.X;
            for (var row = 0; row < block.Height; row++)
            {
                source.Slice(start + (row * width), block.Width).CopyTo(destination[(row * block.Width)..]);
            }

            return;
        }

        ExtendEdges(source, width, height, block, destination);
    }

    /// <summary>Replicates the edge samples that will be cropped by the conformance window.</summary>
    /// <param name="source">The tightly packed source plane.</param>
    /// <param name="width">The source width in samples.</param>
    /// <param name="height">The source height in samples.</param>
    /// <param name="block">The region including the cropped padding.</param>
    /// <param name="destination">The tightly packed block.</param>
    private static void ExtendEdges(ReadOnlySpan<byte> source, int width, int height, BlockRect block, Span<byte> destination)
    {
        var columns = Math.Min(block.Width, width - block.X);
        for (var row = 0; row < block.Height; row++)
        {
            var start = (Math.Min(block.Y + row, height - 1) * width) + block.X;
            var target = destination.Slice(row * block.Width, block.Width);
            source.Slice(start, columns).CopyTo(target);
            target[columns..].Fill(target[columns - 1]);
        }
    }
}
