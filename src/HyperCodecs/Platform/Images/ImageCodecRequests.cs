// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;

namespace HyperCodecs.Platform.Images;

/// <summary>Checks the requests made of a system image codec, the same way on every system.</summary>
public static class ImageCodecRequests
{
    /// <summary>Checks a decode request.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="destination">The destination for the pixels.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <exception cref="ArgumentException">The source overlaps the destination.</exception>
    public static void CheckDecode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (source.Overlaps(destination))
        {
            throw new ArgumentException("The encoded image overlaps the destination.", nameof(destination));
        }
    }

    /// <summary>Checks an encode request.</summary>
    /// <param name="pixels">The packed, top-down RGBA8 pixels.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="destination">Receives the encoded image.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The pixel buffer length does not match the dimensions.</exception>
    public static void CheckEncode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        cancellationToken.ThrowIfCancellationRequested();
    }
}
