// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.WindowsIcons;

/// <summary>Writes a single-frame ICO or CUR containing a 32-bit DIB and a one-bit opacity mask.</summary>
internal static class WindowsIconWriter
{
    /// <summary>The total bytes preceding the first BGRA pixel.</summary>
    private const int HeaderLength = WindowsIconDirectory.SingleImageOffset + WindowsIconBitmapHeader.InformationLength;

    /// <summary>Computes the exact encoded size, including the directory and double word-aligned mask.</summary>
    /// <param name="size">The image dimensions, from 1 to 256 pixels each.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The number of bytes the writer will append.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int GetEncodedByteCount(ImageSize size, CancellationToken cancellationToken) =>
        WindowsIconDirectory.SingleImageOffset + GetLayout(size, cancellationToken).PayloadLength;

    /// <summary>Appends a Windows bitmap frame. Fully transparent input colours are cleared for legacy compositing.</summary>
    /// <param name="pixels">The exact packed top-down RGBA8 pixels with straight alpha.</param>
    /// <param name="size">The image dimensions, from 1 to 256 pixels each.</param>
    /// <param name="destination">The receiver of the complete icon or cursor.</param>
    /// <param name="fields">The file type and its two directory words.</param>
    /// <param name="cancellationToken">Cancels between scanlines. The writer may contain partial output.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions or pixel length is invalid.</exception>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, WindowsIconDirectoryFields fields, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var layout = GetLayout(size, cancellationToken);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));

        WriteHeader(destination, fields, layout, cancellationToken);
        WriteColorRows(pixels, destination, layout.ColorStride, cancellationToken);
        WriteMaskRows(pixels, destination, layout, cancellationToken);
    }

    /// <summary>Validates the directory's byte-sized dimensions and derives both scanline widths.</summary>
    /// <param name="size">The visible raster dimensions.</param>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <returns>The two strides for the validated dimensions.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is outside the format range.</exception>
    private static BitmapLayout GetLayout(ImageSize size, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, WindowsIconDirectory.ExtendedDimension, nameof(size));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Height, WindowsIconDirectory.ExtendedDimension, nameof(size));
        return new(size, size.Width * ImageSize.PixelBytes, WindowsIconBitmapLayout.Stride(size.Width, WindowsIconBitmapHeader.MonochromeDepth));
    }

    /// <summary>Writes the one-entry directory and the following BITMAPINFOHEADER.</summary>
    /// <param name="destination">The receiver at the start of the encoded file.</param>
    /// <param name="fields">The file type and its two directory words.</param>
    /// <param name="layout">The validated dimensions and byte lengths.</param>
    /// <param name="cancellationToken">Cancels output.</param>
    private static void WriteHeader(IBufferWriter<byte> destination, WindowsIconDirectoryFields fields, BitmapLayout layout, CancellationToken cancellationToken)
    {
        const int HeightOffset = 8;
        const int PlanesOffset = 12;
        const int DepthOffset = 14;
        const int StackedBitmaps = 2;
        cancellationToken.ThrowIfCancellationRequested();
        var header = destination.GetSpan(HeaderLength)[..HeaderLength];
        header.Clear();
        WindowsIconDirectory.WriteSingleEntry(header, layout.Size, fields, layout.PayloadLength);

        // The color bitmap and mask are stored as one double-height, uncompressed DIB.
        var dib = header[WindowsIconDirectory.SingleImageOffset..];
        BinaryPrimitives.WriteInt32LittleEndian(dib, WindowsIconBitmapHeader.InformationLength);
        BinaryPrimitives.WriteInt32LittleEndian(dib[sizeof(uint)..], layout.Size.Width);
        BinaryPrimitives.WriteInt32LittleEndian(dib[HeightOffset..], layout.Size.Height * StackedBitmaps);
        BinaryPrimitives.WriteUInt16LittleEndian(dib[PlanesOffset..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(dib[DepthOffset..], WindowsIconBitmapHeader.BlueGreenRedAlphaDepth);
        destination.Advance(HeaderLength);
    }

    /// <summary>Writes BGRA colour scanlines in bottom-up order.</summary>
    /// <param name="pixels">The top-down RGBA8 raster.</param>
    /// <param name="destination">The writer positioned before the first colour scanline.</param>
    /// <param name="rowBytes">The packed number of bytes in each source row.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    private static void WriteColorRows(ReadOnlySpan<byte> pixels, IBufferWriter<byte> destination, int rowBytes, CancellationToken cancellationToken)
    {
        for (var offset = pixels.Length - rowBytes; offset >= 0; offset -= rowBytes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = destination.GetSpan(rowBytes)[..rowBytes];
            WindowsIconWritePixels.WriteColor(pixels.Slice(offset, rowBytes), row);
            destination.Advance(rowBytes);
        }
    }

    /// <summary>Writes the double word-aligned, bottom-up mask after all colour scanlines.</summary>
    /// <param name="pixels">The top-down RGBA8 raster.</param>
    /// <param name="destination">The writer positioned before the first mask scanline.</param>
    /// <param name="layout">The packed source stride and padded mask stride.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    private static void WriteMaskRows(ReadOnlySpan<byte> pixels, IBufferWriter<byte> destination, BitmapLayout layout, CancellationToken cancellationToken)
    {
        for (var offset = pixels.Length - layout.ColorStride; offset >= 0; offset -= layout.ColorStride)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var mask = destination.GetSpan(layout.MaskStride)[..layout.MaskStride];
            WindowsIconWritePixels.WriteMask(pixels.Slice(offset, layout.ColorStride), mask);
            destination.Advance(layout.MaskStride);
        }
    }

    /// <summary>The dimensions and two stored scanline widths.</summary>
    /// <param name="Size">The visible dimensions.</param>
    /// <param name="ColorStride">The number of bytes in a BGRA scanline.</param>
    /// <param name="MaskStride">The number of bytes in an aligned mask scanline.</param>
    private readonly record struct BitmapLayout(ImageSize Size, int ColorStride, int MaskStride)
    {
        /// <summary>Gets the length of the DIB, excluding the icon or cursor directory.</summary>
        internal int PayloadLength => WindowsIconBitmapHeader.InformationLength + ((ColorStride + MaskStride) * Size.Height);
    }
}
