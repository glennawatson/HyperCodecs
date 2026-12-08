// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Dng;

/// <summary>Expands grayscale or red-green-blue preview rows to opaque red-green-blue-alpha.</summary>
internal static class DngPreviewPixels
{
    /// <summary>The number of pixels emitted per 128-bit vector.</summary>
    private const int PixelsPerVector = 4;

    /// <summary>The blue channel offset.</summary>
    private const int Blue = 2;

    /// <summary>The alpha channel offset.</summary>
    private const int Alpha = 3;

    /// <summary>Gets the shuffle indices for four grayscale pixels.</summary>
    private static readonly Vector128<byte> GrayShuffle =
        Vector128.Create((byte)0, 0, 0, 0xFF, 1, 1, 1, 0xFF, 2, 2, 2, 0xFF, 3, 3, 3, 0xFF);

    /// <summary>Gets the shuffle indices for four contiguous red-green-blue pixels.</summary>
    private static readonly Vector128<byte> RedGreenBlueShuffle =
        Vector128.Create((byte)0, 1, 2, 0xFF, 3, 4, 5, 0xFF, 6, 7, 8, 0xFF, 9, 10, 11, 0xFF);

    /// <summary>Gets the mask that sets every output alpha byte.</summary>
    private static readonly Vector128<byte> OpaqueMask =
        Vector128.Create((byte)0, 0, 0, 0xFF, 0, 0, 0, 0xFF, 0, 0, 0, 0xFF, 0, 0, 0, 0xFF);

    /// <summary>Writes one visible row into the output, using a scalar tail.</summary>
    /// <param name="line">The grayscale or red-green-blue row, which may include padded pixels.</param>
    /// <param name="output">The output span starting at this row's first red-green-blue-alpha pixel.</param>
    /// <param name="width">The visible columns to write.</param>
    /// <param name="channels">One for grayscale, or three for red-green-blue.</param>
    internal static void Expand(ReadOnlySpan<byte> line, Span<byte> output, int width, int channels)
    {
        line = line[..(width * channels)];
        var column = Vector128.IsHardwareAccelerated ? ExpandVectors(line, output, channels) : 0;
        for (; column < width; column++)
        {
            var source = column * channels;
            var destination = column * ImageSize.PixelBytes;
            var red = line[source];
            output[destination] = red;
            output[destination + 1] = channels == 1 ? red : line[source + 1];
            output[destination + Blue] = channels == 1 ? red : line[source + Blue];
            output[destination + Alpha] = byte.MaxValue;
        }
    }

    /// <summary>Reads only complete vectors inside the visible source row.</summary>
    /// <param name="input">The source bytes excluding padded pixels.</param>
    /// <param name="output">The destination red-green-blue-alpha row.</param>
    /// <param name="channels">One for grayscale, or three for red-green-blue.</param>
    /// <returns>The number of pixels written, where scalar expansion resumes.</returns>
    private static int ExpandVectors(ReadOnlySpan<byte> input, Span<byte> output, int channels)
    {
        var indices = channels == 1 ? GrayShuffle : RedGreenBlueShuffle;
        var column = 0;
        var step = PixelsPerVector * channels;
        var end = input.Length - Vector128<byte>.Count;
        for (var source = 0; source <= end; source += step)
        {
            var bytes = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(input[source..]));
            var redGreenBlueAlpha = Vector128.Shuffle(bytes, indices) | OpaqueMask;
            redGreenBlueAlpha.CopyTo(output[(column * ImageSize.PixelBytes)..]);
            column += PixelsPerVector;
        }

        return column;
    }
}
