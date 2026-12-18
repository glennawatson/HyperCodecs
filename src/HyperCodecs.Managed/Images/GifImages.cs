// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Images.Gif;

namespace HyperCodecs.Images;

/// <summary>Reads standalone images from GIF87a and GIF89a streams.</summary>
public static class GifImages
{
    /// <summary>Opens the first GIF image for import without validating or decoding later blocks.</summary>
    /// <param name="source">The encoded GIF, which must remain unchanged while using the returned view.</param>
    /// <param name="cancellationToken">Cancels parsing of the screen and the first image.</param>
    /// <returns>A decoder for the first image and its logical screen.</returns>
    /// <exception cref="InvalidDataException">The logical screen or first image header is invalid or incomplete.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GifFirstImage OpenFirstImage(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        OpenFirstImage(source, GifFirstImageReadMode.Strict, cancellationToken);

    /// <summary>Opens the first GIF image with explicit import rules.</summary>
    /// <param name="source">The encoded GIF, which must remain unchanged while using the returned view.</param>
    /// <param name="mode">Whether to require strict data or recover as a PDF image importer.</param>
    /// <param name="cancellationToken">Cancels parsing of the screen and the first image.</param>
    /// <returns>A decoder for the first image and its logical screen.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The read mode is unknown.</exception>
    /// <exception cref="InvalidDataException">The logical screen or first image header is invalid or incomplete.</exception>
    public static GifFirstImage OpenFirstImage(ReadOnlySpan<byte> source, GifFirstImageReadMode mode, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)mode, (uint)GifFirstImageReadMode.PdfCompatible, nameof(mode));
        var screen = GifImage.Open(source, cancellationToken);
        var blocks = screen.Blocks;
        var frame = blocks.ReadFirstFrame(screen.Size, mode, cancellationToken);
        return new(source, screen, frame, new(blocks, frame.Flags), mode);
    }
}
