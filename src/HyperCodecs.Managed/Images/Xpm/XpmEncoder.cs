// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Text;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Xpm;

/// <summary>Writes the X.Org XPM Manual chapter 2 C-array format from straight RGBA8 pixels.</summary>
internal static class XpmEncoder
{
    /// <summary>Space for the array declaration and four decimal header values.</summary>
    private const int HeaderCapacity = 96;

    /// <summary>The largest encoded palette symbol, plus its delimiters and colour.</summary>
    private const int ColorRecordCapacity = 32;

    /// <summary>The number of bits between packed red and green samples.</summary>
    private const int GreenShift = 8;

    /// <summary>The number of bits between packed red and blue samples.</summary>
    private const int BlueShift = 16;

    /// <summary>The number of hexadecimal digits per channel.</summary>
    private const int HexadecimalDigitsPerChannel = 2;

    /// <summary>The hexadecimal digits preceding the blue channel.</summary>
    private const int BlueHexadecimalOffset = 4;

    /// <summary>The number of bits in one hexadecimal digit.</summary>
    private const int HexadecimalDigitBits = 4;

    /// <summary>The mask for the low hexadecimal digit.</summary>
    private const int HexadecimalDigitMask = 0xF;

    /// <summary>Gets the uppercase ASCII digits for colour fields.</summary>
    private static ReadOnlySpan<byte> HexadecimalDigits => "0123456789ABCDEF"u8;

    /// <summary>Writes an XPM3 C string array, preserving opaque colours and the transparency mask.</summary>
    /// <param name="pixels">The exact packed RGBA8 input, in top-down row order.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The writer receiving the XPM array.</param>
    /// <param name="cancellationToken">Cancels encoding; the writer may hold a partial image.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The supplied byte count does not match the image dimensions.</exception>
    /// <exception cref="ArgumentException">The input contains partial alpha, which XPM cannot represent.</exception>
    /// <exception cref="InvalidDataException">The dimensions do not fit in a packed RGBA8 buffer.</exception>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        cancellationToken.ThrowIfCancellationRequested();
        var samples = MemoryMarshal.Cast<byte, uint>(pixels);
        Span<uint> storage = stackalloc uint[XpmColorMap.InitialCapacity * XpmColorMap.WordsPerColor];
        var palette = new XpmColorMap(storage);
        try
        {
            if (!XpmEncoderPalette.TryBuild(samples, ref palette, cancellationToken))
            {
                throw new ArgumentException("XPM only supports fully opaque or fully transparent pixels.", nameof(pixels));
            }

            var symbolWidth = XpmEncoderPalette.SymbolWidth(palette.Count);
            cancellationToken.ThrowIfCancellationRequested();
            WriteHeader(size, palette.Count, symbolWidth, destination);
            WritePalette(palette.Colors, symbolWidth, destination, cancellationToken);
            WriteRows(samples, size.Width, palette.Lookup, symbolWidth, destination, cancellationToken);
            destination.Write("};\n"u8);
        }
        finally
        {
            palette.Dispose();
        }
    }

    /// <summary>Writes the C declaration and invariant decimal values record.</summary>
    /// <param name="size">The image dimensions.</param>
    /// <param name="count">The number of distinct palette entries.</param>
    /// <param name="symbolWidth">The bytes in every pixel symbol.</param>
    /// <param name="destination">The output writer.</param>
    private static void WriteHeader(ImageSize size, int count, int symbolWidth, IBufferWriter<byte> destination)
    {
        var header = destination.GetSpan(HeaderCapacity);
        var prefix = "/* XPM */\nstatic char *image[] = {\n\""u8;
        prefix.CopyTo(header);
        var offset = prefix.Length;
        ReadOnlySpan<int> values = [size.Width, size.Height, count, symbolWidth];
        foreach (var value in values)
        {
            // HeaderCapacity holds the prefix and four Int32 values, so this write cannot run out of space.
            _ = Utf8Formatter.TryFormat(value, header[offset..], out var written);
            offset += written;
            header[offset] = (byte)' ';
            offset++;
        }

        var suffix = "\",\n"u8;
        offset--;
        suffix.CopyTo(header[offset..]);
        destination.Advance(offset + suffix.Length);
    }

    /// <summary>Writes one colour record per index, including a single entry for transparency.</summary>
    /// <param name="colors">The colors in symbol-index order.</param>
    /// <param name="symbolWidth">The bytes in each symbol.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels palette writing.</param>
    private static void WritePalette(ReadOnlySpan<uint> colors, int symbolWidth, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        for (var index = 0; index < colors.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            WriteColorRecord(colors[index], index, symbolWidth, destination);
        }
    }

    /// <summary>Writes a colour record using an exact RGB literal or the XPM transparent colour.</summary>
    /// <param name="color">The packed palette colour, or zero for transparency.</param>
    /// <param name="index">The palette entry's symbol index.</param>
    /// <param name="symbolWidth">The width of the entry's symbol.</param>
    /// <param name="destination">The output writer.</param>
    private static void WriteColorRecord(uint color, int index, int symbolWidth, IBufferWriter<byte> destination)
    {
        var record = destination.GetSpan(ColorRecordCapacity);
        record[0] = (byte)'"';
        XpmEncoderPalette.WriteSymbol(index, record.Slice(1, symbolWidth));
        var offset = 1 + symbolWidth;
        " c "u8.CopyTo(record[offset..]);
        offset += " c "u8.Length;
        offset += WriteColor(color, record[offset..]);
        "\",\n"u8.CopyTo(record[offset..]);
        destination.Advance(offset + "\",\n"u8.Length);
    }

    /// <summary>Writes the colour value of a palette record.</summary>
    /// <param name="color">The packed palette colour, or zero for transparency.</param>
    /// <param name="text">Space for the largest colour token.</param>
    /// <returns>The number of colour bytes written.</returns>
    private static int WriteColor(uint color, Span<byte> text)
    {
        if (color == 0)
        {
            "None"u8.CopyTo(text);
            return "None"u8.Length;
        }

        text[0] = (byte)'#';
        WriteHexadecimal((byte)color, text[1..]);
        WriteHexadecimal((byte)(color >> GreenShift), text[(1 + HexadecimalDigitsPerChannel)..]);
        WriteHexadecimal((byte)(color >> BlueShift), text[(1 + BlueHexadecimalOffset)..]);
        return "#RRGGBB"u8.Length;
    }

    /// <summary>Writes a channel as two hexadecimal digits.</summary>
    /// <param name="value">The eight-bit channel.</param>
    /// <param name="text">The output beginning at this channel.</param>
    private static void WriteHexadecimal(byte value, Span<byte> text)
    {
        text[0] = HexadecimalDigits[value >> HexadecimalDigitBits];
        text[1] = HexadecimalDigits[value & HexadecimalDigitMask];
    }

    /// <summary>Writes one quoted pixel string per raster row.</summary>
    /// <param name="pixels">The native raster words in display order.</param>
    /// <param name="width">The width of a row in pixels.</param>
    /// <param name="palette">The validated map of every raster color to its symbol.</param>
    /// <param name="symbolWidth">The bytes in every pixel symbol.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels row writing.</param>
    private static void WriteRows(
        ReadOnlySpan<uint> pixels,
        int width,
        scoped in XpmColorLookup palette,
        int symbolWidth,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            destination.Write("\""u8);
            WriteRow(pixels[..width], palette, symbolWidth, destination, cancellationToken);
            pixels = pixels[width..];
            destination.Write(pixels.IsEmpty ? "\"\n"u8 : "\",\n"u8);
        }
    }

    /// <summary>Emits a row in bounded chunks even when a single row is very wide.</summary>
    /// <param name="row">The pixel words in the row.</param>
    /// <param name="palette">The validated map of every raster color to its symbol.</param>
    /// <param name="symbolWidth">The bytes in every pixel symbol.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels chunk writing.</param>
    private static void WriteRow(
        ReadOnlySpan<uint> row,
        scoped in XpmColorLookup palette,
        int symbolWidth,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        while (!row.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(row.Length, XpmEncoderPalette.ChunkPixels);
            var bytes = count * symbolWidth;
            WriteSymbols(row[..count], palette, symbolWidth, destination.GetSpan(bytes)[..bytes]);
            destination.Advance(bytes);
            row = row[count..];
        }
    }

    /// <summary>Writes the exact fixed-width symbols for a validated pixel chunk.</summary>
    /// <param name="pixels">The pixels in the chunk.</param>
    /// <param name="palette">The validated map of every raster color to its symbol.</param>
    /// <param name="symbolWidth">The width of each symbol.</param>
    /// <param name="text">The output span sized for the chunk.</param>
    private static void WriteSymbols(ReadOnlySpan<uint> pixels, scoped in XpmColorLookup palette, int symbolWidth, Span<byte> text)
    {
        if (palette.Count == 1)
        {
            text.Fill(XpmEncoderPalette.Symbols[0]);
            return;
        }

        if (symbolWidth == 1)
        {
            for (var index = 0; index < pixels.Length; index++)
            {
                text[index] = XpmEncoderPalette.Symbols[palette.GetIndex(XpmEncoderPalette.ColorKey(pixels[index]))];
            }

            return;
        }

        foreach (var pixel in pixels)
        {
            XpmEncoderPalette.WriteSymbol(palette.GetIndex(XpmEncoderPalette.ColorKey(pixel)), text[..symbolWidth]);
            text = text[symbolWidth..];
        }
    }
}
