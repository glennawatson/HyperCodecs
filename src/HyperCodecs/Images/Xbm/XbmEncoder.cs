// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Xbm;

/// <summary>Writes monochrome X11 bitmaps as ASCII C declarations.</summary>
public static class XbmEncoder
{
    /// <summary>Writes a bitmap named <c>bitmap</c> without hotspot declarations.</summary>
    /// <param name="pixels">The exact packed, top-down RGBA8 raster. RGB sums below 384 become black; alpha is ignored.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">Appends the encoded bitmap.</param>
    /// <param name="cancellationToken">Cancels writing; the destination may contain partial output.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The image dimensions or source length are invalid.</exception>
    public static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(destination);
        ValidateDimensions(size);
        ValidateRedGreenBlueAlphaLength(pixels, size);

        XbmText.WriteHeader(destination, size, "bitmap"u8, -1, -1);
        WriteRedGreenBlueAlpha(pixels, size, destination, cancellationToken);
    }

    /// <summary>Writes a bitmap from packed RGBA8 pixels with the requested symbol and hotspot.</summary>
    /// <param name="pixels">The exact packed, top-down RGBA8 raster. RGB sums below 384 become black; alpha is ignored.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="options">The symbol name and hotspot coordinates.</param>
    /// <param name="destination">Appends the encoded bitmap.</param>
    /// <param name="cancellationToken">Cancels writing; the destination may contain partial output.</param>
    /// <exception cref="ArgumentNullException">The destination or symbol name is null.</exception>
    /// <exception cref="ArgumentException">The symbol name is not an ASCII C identifier.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The image dimensions, hotspot or source length are invalid.</exception>
    public static void Encode(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        XbmEncodeOptions options,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(destination);
        ValidateOptions(size, options);
        ValidateRedGreenBlueAlphaLength(pixels, size);

        XbmText.WriteHeader(destination, size, options);
        WriteRedGreenBlueAlpha(pixels, size, destination, cancellationToken);
    }

    /// <summary>Writes a bitmap from packed 1-bit samples without converting colour.</summary>
    /// <param name="bits">The top-down raster, with each row starting on a byte boundary. The first pixel is the low bit and a set bit is black.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="options">The symbol name and hotspot coordinates.</param>
    /// <param name="destination">Appends the encoded bitmap.</param>
    /// <param name="cancellationToken">Cancels writing; the destination may contain partial output.</param>
    /// <exception cref="ArgumentNullException">The destination or symbol name is null.</exception>
    /// <exception cref="ArgumentException">The symbol name is not an ASCII C identifier.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The image dimensions, hotspot or source length are invalid.</exception>
    public static void EncodePacked(
        ReadOnlySpan<byte> bits,
        ImageSize size,
        XbmEncodeOptions options,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(destination);
        ValidateOptions(size, options);
        var stride = ((size.Width - 1) / XbmPack.ByteBits) + 1;
        ArgumentOutOfRangeException.ThrowIfNotEqual((long)bits.Length, (long)stride * size.Height, nameof(bits));

        var tailBits = ((size.Width - 1) % XbmPack.ByteBits) + 1;
        var tailMask = (byte)((1 << tailBits) - 1);
        XbmText.WriteHeader(destination, size, options);
        XbmEncodeRows.WritePacked(bits, stride, tailMask, destination, cancellationToken);
        XbmText.WriteEnd(destination, cancellationToken);
    }

    /// <summary>Rejects invalid declarations before modifying the writer.</summary>
    /// <param name="size">The image dimensions.</param>
    /// <param name="options">The declaration options.</param>
    private static void ValidateOptions(ImageSize size, XbmEncodeOptions options)
    {
        ValidateDimensions(size);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.HotspotX, -1, nameof(options));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(options.HotspotX, size.Width, nameof(options));
        ArgumentOutOfRangeException.ThrowIfLessThan(options.HotspotY, -1, nameof(options));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(options.HotspotY, size.Height, nameof(options));
        XbmText.ValidateName(options.Name);
    }

    /// <summary>Rejects empty or negative dimensions.</summary>
    /// <param name="size">The image dimensions.</param>
    private static void ValidateDimensions(ImageSize size)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
    }

    /// <summary>Checks that the exact RGBA byte count fits in a span.</summary>
    /// <param name="pixels">The packed raster.</param>
    /// <param name="size">The positive image dimensions.</param>
    private static void ValidateRedGreenBlueAlphaLength(ReadOnlySpan<byte> pixels, ImageSize size)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((long)size.Width * size.Height, int.MaxValue / (long)ImageSize.PixelBytes, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
    }

    /// <summary>Appends the RGBA raster as packed bitmap rows and closes the declaration.</summary>
    /// <param name="pixels">The packed raster.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">Receives the ASCII bytes.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    private static void WriteRedGreenBlueAlpha(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        XbmEncodeRows.WriteRedGreenBlueAlpha(pixels, size.Width * ImageSize.PixelBytes, destination, cancellationToken);
        XbmText.WriteEnd(destination, cancellationToken);
    }
}
