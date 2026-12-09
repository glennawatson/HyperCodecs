// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Tiff;

/// <summary>Interpolates and converts four adjacent pixels with horizontally half-resolution chroma.</summary>
internal static class TiffLumaChromaHorizontalDouble
{
    /// <summary>The number of chroma intervals covered by four output pixels.</summary>
    private const int ChromaIntervals = 2;

    /// <summary>The centered weighting of the right neighbor at the first pixel of an interval.</summary>
    private const float Quarter = 0.25F;

    /// <summary>The weighting halfway from one sample center to the next.</summary>
    private const float Half = 0.5F;

    /// <summary>The centered weighting of the right neighbor at the second pixel of an interval.</summary>
    private const float ThreeQuarters = 0.75F;

    /// <summary>Replicates each first center across two luma pixels.</summary>
    private static readonly Vector128<int> LeftLanes = Vector128.Create(0, 0, 1, 1);

    /// <summary>Replicates each second center across two luma pixels.</summary>
    private static readonly Vector128<int> RightLanes = Vector128.Create(1, 1, ChromaIntervals, ChromaIntervals);

    /// <summary>Converts the row interior without edge clamps or per-pixel coordinates.</summary>
    /// <param name="pixels">A row starting at the first complete chroma interval.</param>
    /// <param name="chroma">The neighboring sample rows.</param>
    /// <param name="centered">Whether the first luma is one quarter of the way to the next center.</param>
    /// <param name="matrix">The page color transform.</param>
    /// <returns>The number of pixels covered by vector groups.</returns>
    internal static int Convert(Span<byte> pixels, scoped TiffLumaChromaRows chroma, bool centered, in TiffLumaChromaMatrix matrix)
    {
        var horizontal = centered ? Vector128.Create(Quarter, ThreeQuarters, Quarter, ThreeQuarters) : Vector128.Create(0, Half, 0, Half);
        var vertical = Vector128.Create(chroma.Weight);
        var colors = TiffLumaChromaColorVectors.Create(matrix);
        var last = chroma.TopBlue.Length - ChromaIntervals;
        var first = 0;
        var written = 0;
        while (first < last && written <= pixels.Length - Vector128<byte>.Count)
        {
            var chromaBlue = Interpolate(chroma.TopBlue, chroma.BottomBlue, first, vertical, horizontal);
            var chromaRed = Interpolate(chroma.TopRed, chroma.BottomRed, first, vertical, horizontal);
            var source = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(pixels), (nuint)written).AsInt32();
            var luma = Vector128.ConvertToSingle(source & Vector128.Create((int)byte.MaxValue));
            var redGreenBlueAlpha = TiffLumaChromaColorVectors.Pack(colors, luma, chromaBlue, chromaRed);
            redGreenBlueAlpha.StoreUnsafe(ref MemoryMarshal.GetReference(pixels), (nuint)written);
            first += ChromaIntervals;
            written += Vector128<byte>.Count;
        }

        return written / ImageSize.PixelBytes;
    }

    /// <summary>Combines two neighboring chroma intervals, starting with the vertical interpolation.</summary>
    /// <param name="top">The earlier row.</param>
    /// <param name="bottom">The later row.</param>
    /// <param name="index">The first of the three neighboring centers.</param>
    /// <param name="vertical">The fraction of the later row.</param>
    /// <param name="horizontal">The fractions of the later horizontal centers.</param>
    /// <returns>The reconstructed chroma codes in luma pixel order.</returns>
    private static Vector128<float> Interpolate(ReadOnlySpan<byte> top, ReadOnlySpan<byte> bottom, int index, Vector128<float> vertical, Vector128<float> horizontal)
    {
        var earlier = Vector128.Create((float)top[index], top[index + 1], top[index + ChromaIntervals], 0);
        var later = Vector128.Create((float)bottom[index], bottom[index + 1], bottom[index + ChromaIntervals], 0);
        var centers = earlier + ((later - earlier) * vertical);
        var left = Vector128.Shuffle(centers, LeftLanes);
        var right = Vector128.Shuffle(centers, RightLanes);
        return left + ((right - left) * horizontal);
    }
}
