// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp6;

/// <summary>Copies the visible part of decoded VP6 planes into an output picture.</summary>
internal static class Vp6FrameWriter
{
    /// <summary>Copies the top-left visible area of each plane, turning bottom-up pictures the right way up first.</summary>
    /// <param name="colour">The decoded colour planes.</param>
    /// <param name="alpha">The decoded alpha plane, or null.</param>
    /// <param name="frame">The output picture, whose size is the visible size.</param>
    /// <param name="isBottomUp">Whether the coded rows run from the bottom of the picture.</param>
    internal static void Write(Vp6Planes colour, Vp6Planes? alpha, VideoFrame frame, bool isBottomUp)
    {
        CopyPlane(colour.Luma, colour.LumaWidth, colour.LumaHeight, frame.Y, frame.Width, frame.Height, isBottomUp);
        CopyPlane(colour.ChromaBlue, colour.ChromaWidth, colour.ChromaHeight, frame.U, frame.ChromaWidth, frame.ChromaHeight, isBottomUp);
        CopyPlane(colour.ChromaRed, colour.ChromaWidth, colour.ChromaHeight, frame.V, frame.ChromaWidth, frame.ChromaHeight, isBottomUp);
        if (alpha is not null)
        {
            CopyPlane(alpha.Luma, alpha.LumaWidth, alpha.LumaHeight, frame.Alpha, frame.Width, frame.Height, isBottomUp);
        }
    }

    /// <summary>Copies the visible rows of one plane.</summary>
    /// <param name="source">The coded plane.</param>
    /// <param name="sourceWidth">The coded width.</param>
    /// <param name="sourceHeight">The coded height.</param>
    /// <param name="destination">The output plane.</param>
    /// <param name="width">The visible width.</param>
    /// <param name="height">The visible height.</param>
    /// <param name="isBottomUp">Whether the coded rows run from the bottom of the picture.</param>
    private static void CopyPlane(byte[] source, int sourceWidth, int sourceHeight, byte[] destination, int width, int height, bool isBottomUp)
    {
        for (var row = 0; row < height; row++)
        {
            var sourceRow = isBottomUp ? sourceHeight - 1 - row : row;
            source.AsSpan(sourceRow * sourceWidth, width).CopyTo(destination.AsSpan(row * width, width));
        }
    }
}
