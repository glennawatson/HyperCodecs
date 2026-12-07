// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Tiff;

/// <summary>The shape and file locations of uncompressed RGBA8 strips.</summary>
/// <param name="RowBytes">Bytes in a stored row.</param>
/// <param name="Height">The full image height in rows.</param>
/// <param name="RowsPerStrip">The number of rows in a full strip.</param>
internal readonly record struct BigTiffStripLayout(ulong RowBytes, int Height, int RowsPerStrip)
{
    /// <summary>The target strip size in TIFF 6.0 section 7.</summary>
    private const int TargetStripBytes = 8_192;

    /// <summary>The mask for the low bits of an eight-byte-aligned address.</summary>
    private const ulong AlignmentMask = sizeof(ulong) - 1;

    /// <summary>Gets the strip count, including a partial last strip.</summary>
    internal int Count => ((Height - 1) / RowsPerStrip) + 1;

    /// <summary>Gets the bytes in one out-of-line LONG8 table, or zero when the value is inline.</summary>
    internal ulong TableBytes => Count == 1 ? 0 : (ulong)Count * sizeof(ulong);

    /// <summary>Gets the bytes of RGBA8 samples in the whole image, excluding strip padding.</summary>
    internal ulong PixelBytes => RowBytes * (uint)Height;

    /// <summary>Gets the file offset of the first strip.</summary>
    internal ulong FirstOffset => BigTiffDirectoryWriter.MetadataBytes + TableBytes + TableBytes;

    /// <summary>Gets the bytes of samples in a full strip.</summary>
    internal ulong FullBytes => RowBytes * (uint)RowsPerStrip;

    /// <summary>Gets the distance between successive strip starts, including alignment bytes.</summary>
    internal ulong Stride => (FullBytes + AlignmentMask) & ~AlignmentMask;

    /// <summary>Gets the zero bytes between a full strip and the next strip.</summary>
    internal int Padding => (int)(Stride - FullBytes);

    /// <summary>Creates a layout whose directory and strips can all be addressed with unsigned 64-bit offsets.</summary>
    /// <param name="size">The image dimensions in pixels.</param>
    /// <returns>The strip layout.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions are not positive or the file would exceed 64-bit offsets.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static BigTiffStripLayout Create(ImageSize size) => Create(size, TargetStripBytes);

    /// <summary>Creates a layout with the supplied uncompressed strip target.</summary>
    /// <param name="size">The image dimensions in pixels.</param>
    /// <param name="targetBytes">The preferred size of a strip.</param>
    /// <returns>The strip layout.</returns>
    internal static BigTiffStripLayout Create(ImageSize size, int targetBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        var rowBytes = (ulong)size.Width * ImageSize.PixelBytes;
        var rowsPerStrip = Math.Clamp((int)((uint)targetBytes / rowBytes), 1, size.Height);
        var layout = new BigTiffStripLayout(rowBytes, size.Height, rowsPerStrip);
        var paddingBytes = (ulong)(layout.Count - 1) * (uint)layout.Padding;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(layout.PixelBytes, ulong.MaxValue - layout.FirstOffset - paddingBytes, nameof(size));
        return layout;
    }

    /// <summary>Returns the file-relative offset of a strip.</summary>
    /// <param name="index">The zero-based strip index.</param>
    /// <returns>An eight-byte-aligned address.</returns>
    internal ulong Offset(int index) => FirstOffset + ((ulong)index * Stride);

    /// <summary>Returns a strip's byte count, excluding alignment bytes.</summary>
    /// <param name="index">The zero-based strip index.</param>
    /// <returns>The bytes in the stored pixel rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ulong ByteCount(int index) => Math.Min(FullBytes, RowBytes * (uint)(Height - (index * RowsPerStrip)));
}
