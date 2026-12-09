// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;

namespace HyperCodecs.Platform.Images;

/// <summary>Uses the operating system's optional image codecs without changing the managed defaults.</summary>
public static class PlatformImageCodecs
{
    /// <summary>Asks the system codec for the first frame's encoded dimensions.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="size">Receives the encoded dimensions on success.</param>
    /// <param name="reason">Receives the reason when no system codec can open the image.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>Whether the system codec read the dimensions.</returns>
    public static bool TryGetSize(ReadOnlySpan<byte> source, out ImageSize size, out string? reason, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return SystemImageCodecs.TryGetSize(source, out size, out reason, cancellationToken);
    }

    /// <summary>Asks the system codec to decode the first frame to packed, top-down RGBA8 with straight alpha.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="destination">A separate destination with at least four bytes per pixel; a failed decode can leave partial output.</param>
    /// <param name="size">Receives the decoded dimensions on success.</param>
    /// <param name="reason">Receives why the system codec could not decode the image.</param>
    /// <param name="cancellationToken">Cancels the request before or between native calls.</param>
    /// <returns>Whether the image was decoded.</returns>
    /// <exception cref="ArgumentException">The source overlaps the destination.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The destination cannot hold the decoded pixels.</exception>
    public static bool TryDecode(ReadOnlySpan<byte> source, Span<byte> destination, out ImageSize size, out string? reason, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (source.Overlaps(destination))
        {
            throw new ArgumentException("The encoded image overlaps the destination.", nameof(destination));
        }

        return SystemImageCodecs.TryDecode(source, destination, out size, out reason, cancellationToken);
    }

    /// <summary>Asks the system codec to write a format it supports.</summary>
    /// <param name="format">The requested output format.</param>
    /// <param name="pixels">The exact packed, top-down RGBA8 pixels with straight alpha.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="destination">Receives the complete encoded image on success.</param>
    /// <param name="reason">Receives why the system encoder could not write the image.</param>
    /// <param name="cancellationToken">Cancels the request before or between native calls.</param>
    /// <returns>Whether an image was written.</returns>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The pixel buffer length does not match the dimensions.</exception>
    public static bool TryEncode(ImageFileFormat format, ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, out string? reason, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        cancellationToken.ThrowIfCancellationRequested();
        return SystemImageCodecs.TryEncode(format, pixels, size, destination, out reason, cancellationToken);
    }
}
