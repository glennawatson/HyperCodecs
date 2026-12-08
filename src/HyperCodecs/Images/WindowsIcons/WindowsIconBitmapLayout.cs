// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.WindowsIcons;

/// <summary>The validated offsets and scanline widths of a Windows image bitmap.</summary>
/// <param name="PaletteOffset">The byte offset of the RGBQUAD palette.</param>
/// <param name="PixelOffset">The byte offset of the XOR bitmap.</param>
/// <param name="MaskOffset">The byte offset of the AND mask.</param>
/// <param name="PixelStride">The padded XOR row length.</param>
/// <param name="MaskStride">The padded AND row length, or zero if absent.</param>
/// <param name="Channels">The channel masks for bitfield pixels.</param>
internal readonly record struct WindowsIconBitmapLayout(
    int PaletteOffset,
    int PixelOffset,
    int MaskOffset,
    int PixelStride,
    int MaskStride,
    WindowsIconChannelsMasks Channels)
{
    /// <summary>The number of bytes per RGBQUAD palette entry.</summary>
    internal const int PaletteEntryBytes = sizeof(uint);

    /// <summary>The number of bits per byte.</summary>
    internal const int BitsPerByte = 8;

    /// <summary>Reads offsets and rows without slicing outside the declared image payload.</summary>
    /// <param name="source">The DIB payload.</param>
    /// <param name="size">The visible dimensions.</param>
    /// <param name="header">The validated DIB header.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The complete bitmap layout.</returns>
    /// <exception cref="InvalidDataException">The palette, color bitmap or opacity mask is truncated.</exception>
    internal static WindowsIconBitmapLayout Read(ReadOnlySpan<byte> source, ImageSize size, WindowsIconBitmapHeader header, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var channels = ReadChannels(source, header, out var paletteOffset);
        var colors = ReadPaletteLength(source, paletteOffset, header.Depth);
        var pixelOffset = paletteOffset + (colors * PaletteEntryBytes);
        var pixelStride = Stride(size.Width, header.Depth);
        var pixelLength = pixelStride * size.Height;
        if (pixelLength > source.Length - pixelOffset)
        {
            throw new InvalidDataException("The Windows image bitmap pixels are truncated.");
        }

        var maskOffset = pixelOffset + pixelLength;
        var maskStride = Stride(size.Width, 1);
        if (source.Length - maskOffset >= maskStride * size.Height)
        {
            return new(paletteOffset, pixelOffset, maskOffset, pixelStride, maskStride, channels);
        }

        // Some 32-bit writers omit the AND mask when the DIB carries its own alpha.
        if (source.Length != maskOffset || (header.Depth != WindowsIconBitmapHeader.BlueGreenRedAlphaDepth && channels.Alpha == 0))
        {
            throw new InvalidDataException("The Windows image bitmap opacity mask is truncated.");
        }

        return new(paletteOffset, pixelOffset, maskOffset, pixelStride, 0, channels);
    }

    /// <summary>Rounds the row width to the next double word boundary.</summary>
    /// <param name="width">The row width in pixels.</param>
    /// <param name="depth">The bits per pixel.</param>
    /// <returns>The row width in bytes.</returns>
    internal static int Stride(int width, int depth)
    {
        const int BitsPerDoubleWord = sizeof(uint) * BitsPerByte;
        return ((((width * depth) + BitsPerDoubleWord) - 1) / BitsPerDoubleWord) * sizeof(uint);
    }

    /// <summary>Reads explicit channel masks or selects the implicit RGB555 layout.</summary>
    /// <param name="source">The DIB payload.</param>
    /// <param name="header">The validated DIB header.</param>
    /// <param name="paletteOffset">The offset following the header and any trailing channel masks.</param>
    /// <returns>The bitfield masks, or the default zero masks for byte and indexed layouts.</returns>
    /// <exception cref="InvalidDataException">The channel masks do not fit in the bitmap.</exception>
    private static WindowsIconChannelsMasks ReadChannels(ReadOnlySpan<byte> source, WindowsIconBitmapHeader header, out int paletteOffset)
    {
        const int RedGreenBlueMasksLength = 12;
        const int RedGreenBlueAlphaMasksLength = 16;
        paletteOffset = header.HeaderLength;
        if (header.Compression == WindowsIconBitmapHeader.RedGreenBlue)
        {
            return header.Depth == WindowsIconBitmapHeader.WordDepth ? WindowsIconChannels.RedGreenBlue555 : default;
        }

        var hasAlpha = header.Compression == WindowsIconBitmapHeader.AlphaBitfields || header.HeaderLength >= WindowsIconBitmapHeader.V3Length;
        var maskLength = hasAlpha ? RedGreenBlueAlphaMasksLength : RedGreenBlueMasksLength;
        var endOfMasks = WindowsIconBitmapHeader.InformationLength + maskLength;
        if (endOfMasks > source.Length || (hasAlpha && header.HeaderLength == WindowsIconBitmapHeader.V2Length))
        {
            throw new InvalidDataException("The Windows image bitmap channel masks are truncated.");
        }

        paletteOffset = Math.Max(paletteOffset, endOfMasks);
        return WindowsIconChannels.Read(source.Slice(WindowsIconBitmapHeader.InformationLength, maskLength), header.Depth, hasAlpha);
    }

    /// <summary>Reads the palette length including the default table length for indexed depths.</summary>
    /// <param name="source">The DIB payload.</param>
    /// <param name="offset">The start of the palette after the bitmap header and any channel masks.</param>
    /// <param name="depth">The number of bits per color pixel.</param>
    /// <returns>The number of RGBQUAD records before the pixels.</returns>
    /// <exception cref="InvalidDataException">The palette is truncated or exceeds the number of colors for its depth.</exception>
    private static int ReadPaletteLength(ReadOnlySpan<byte> source, int offset, int depth)
    {
        const int ColorsUsedOffset = 32;
        var maximum = 1UL << depth;
        ulong length = BinaryPrimitives.ReadUInt32LittleEndian(source[ColorsUsedOffset..]);
        if (length == 0 && depth <= WindowsIconBitmapHeader.IndexedDepth)
        {
            length = maximum;
        }

        if (length > maximum || length > (uint)((source.Length - offset) / PaletteEntryBytes))
        {
            throw new InvalidDataException("The Windows image bitmap palette is truncated or has too many entries.");
        }

        return (int)length;
    }
}
