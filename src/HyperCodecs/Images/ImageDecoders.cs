// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Bmp;
using HyperCodecs.Images.Gif;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Images.JpegLs;
using HyperCodecs.Images.Png;
using HyperCodecs.Images.Webp;

namespace HyperCodecs.Images;

/// <summary>Reads still raster images from encoded bytes.</summary>
public static class ImageDecoders
{
    /// <summary>Reads the dimensions of a supported raster image without decoding pixels.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The dimensions in pixels.</returns>
    /// <exception cref="NotSupportedException">The raster format is not supported.</exception>
    public static ImageSize GetSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (PngImage.Matches(source))
        {
            return PngImage.GetSize(source, cancellationToken);
        }

        if (JpegHeader.Matches(source))
        {
            return JpegLsImage.Matches(source, cancellationToken)
                ? JpegLsImage.GetSize(source, cancellationToken)
                : JpegHeader.Read(source, sizeOnly: true, cancellationToken).Size;
        }

        if (TiffImages.Matches(source))
        {
            return TiffImages.GetSize(source, 0, cancellationToken);
        }

        if (GifImage.Matches(source))
        {
            return GifImage.GetSize(source, cancellationToken);
        }

        if (WebpImage.Matches(source))
        {
            return WebpImage.GetSize(source, cancellationToken);
        }

        return BmpFileHeader.Matches(source)
            ? BmpImages.GetSize(source, cancellationToken)
            : LegacyRasterImages.GetSize(source, cancellationToken);
    }

    /// <summary>Writes packed, top-down, straight-alpha RGBA8 pixels without colour management.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="destination">The output buffer, at least four bytes per pixel.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The dimensions of the decoded image.</returns>
    /// <exception cref="NotSupportedException">The raster format is not supported.</exception>
    public static ImageSize Decode(ReadOnlyMemory<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (PngImage.Matches(source.Span))
        {
            return PngImage.Decode(source, destination, cancellationToken);
        }

        if (JpegHeader.Matches(source.Span))
        {
            return JpegLsImage.Matches(source.Span, cancellationToken)
                ? JpegLsImage.Decode(source.Span, destination, cancellationToken)
                : JpegXtImages.Decode(source, destination, cancellationToken);
        }

        if (TiffImages.Matches(source.Span))
        {
            return TiffImages.Decode(source, 0, destination, cancellationToken);
        }

        if (GifImage.Matches(source.Span))
        {
            return GifImage.Decode(source, destination, cancellationToken);
        }

        if (WebpImage.Matches(source.Span))
        {
            return WebpImage.Decode(source, destination, cancellationToken);
        }

        return BmpFileHeader.Matches(source.Span)
            ? BmpImages.Decode(source, destination, cancellationToken)
            : LegacyRasterImages.Decode(source, destination, cancellationToken);
    }

    /// <summary>Decodes a raster into a new packed RGBA8 image.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>The decoded image, without automatic colour management.</returns>
    /// <exception cref="InvalidDataException">The decoded dimensions differ from the header.</exception>
    public static RgbaImage Load(ReadOnlyMemory<byte> source, CancellationToken cancellationToken)
    {
        var size = GetSize(source.Span, cancellationToken);
        var pixels = GC.AllocateUninitializedArray<byte>(size.RgbaByteCount);
        if (Decode(source, pixels, cancellationToken) != size)
        {
            throw new InvalidDataException("The decoded raster dimensions do not match the header.");
        }

        return new(size, pixels);
    }
}
