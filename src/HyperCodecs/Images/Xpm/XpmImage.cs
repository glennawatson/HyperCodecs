// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Xpm;

/// <summary>Decodes palette-based XPM images to straight-alpha RGBA8.</summary>
internal static class XpmImage
{
    /// <summary>Checks for an XPM signature.</summary>
    /// <param name="source">The raster bytes.</param>
    /// <returns>Whether the image is XPM.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Matches(ReadOnlySpan<byte> source) => XpmText.Matches(source);

    /// <summary>Reads image dimensions without parsing the palette.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The stored dimensions.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ImageSize GetSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken) => ReadHeader(source, cancellationToken).Size;

    /// <summary>Reads the XPM values record without decoding pixels.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The stored image values.</returns>
    internal static XpmHeader ReadHeader(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        using var reader = new XpmText(source, cancellationToken);
        return XpmHeader.Read(reader.Read(), source.Length);
    }

    /// <summary>Decodes rows into a caller-owned pixel span.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="destination">The destination for packed top-down RGBA8 pixels.</param>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>The decoded dimensions.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The destination does not hold the declared image.</exception>
    internal static ImageSize Decode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var reader = new XpmText(source, cancellationToken);
        try
        {
            var header = XpmHeader.Read(reader.Read(), source.Length);
            ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, header.Size.RgbaByteCount, nameof(destination));

            if (header.SymbolLength == 1)
            {
                DecodeSingleByte(ref reader, header, destination);
            }
            else
            {
                DecodeMultiByte(ref reader, header, destination);
            }

            if (header.HasExtensions)
            {
                ReadExtensions(ref reader);
            }

            reader.Finish();
            return header.Size;
        }
        finally
        {
            reader.Dispose();
        }
    }

    /// <summary>Uses a direct lookup table when symbols consist of one byte.</summary>
    /// <param name="reader">The reader at the palette.</param>
    /// <param name="header">The image values.</param>
    /// <param name="destination">The RGBA output.</param>
    /// <exception cref="InvalidDataException">The palette defines a symbol more than once.</exception>
    private static void DecodeSingleByte(ref XpmText reader, in XpmHeader header, scoped Span<byte> destination)
    {
        Span<ulong> palette = stackalloc ulong[byte.MaxValue + 1];
        palette.Clear();
        for (var index = 0; index < header.ColorCount; index++)
        {
            var color = ReadPaletteRecord(ref reader, header.SymbolLength);
            var symbol = color[0];
            if (palette[symbol] != 0)
            {
                throw new InvalidDataException("The XPM palette repeats a symbol.");
            }

            // Zero means an undefined symbol, not a valid transparent pixel.
            palette[symbol] = (ulong)XpmColors.Read(color[1..]) + 1;
        }

        var rowBytes = header.Size.Width * ImageSize.PixelBytes;
        for (var row = 0; row < header.Size.Height; row++)
        {
            ExpandSingleByteRow(ReadPixelRow(ref reader, header.RowLength), palette, destination[..rowBytes]);
            destination = destination[rowBytes..];
        }
    }

    /// <summary>Expands one row using a direct color lookup.</summary>
    /// <param name="symbols">The one-byte symbols in the row.</param>
    /// <param name="palette">The packed pixels plus one, with zero for an undefined symbol.</param>
    /// <param name="destination">The destination for this complete row.</param>
    /// <exception cref="InvalidDataException">A pixel uses an undefined symbol.</exception>
    private static void ExpandSingleByteRow(ReadOnlySpan<byte> symbols, ReadOnlySpan<ulong> palette, Span<byte> destination)
    {
        if (Vector128.IsHardwareAccelerated && symbols.Length >= Vector128<byte>.Count
            && !symbols.ContainsAnyExcept(symbols[0]) && palette[symbols[0]] != 0)
        {
            // The span search and fill both use vector operations on supported runtimes.
            var pixel = (uint)(palette[symbols[0]] - 1);
            MemoryMarshal.Cast<byte, uint>(destination).Fill(BitConverter.IsLittleEndian ? pixel : BinaryPrimitives.ReverseEndianness(pixel));
            return;
        }

        foreach (var symbol in symbols)
        {
            var color = palette[symbol];
            if (color == 0)
            {
                throw new InvalidDataException("An XPM pixel uses an undefined symbol.");
            }

            BinaryPrimitives.WriteUInt32LittleEndian(destination, (uint)(color - 1));
            destination = destination[ImageSize.PixelBytes..];
        }
    }

    /// <summary>Reads and looks up fixed-width symbols longer than one byte.</summary>
    /// <param name="reader">The reader at the palette.</param>
    /// <param name="header">The image values.</param>
    /// <param name="destination">The RGBA output.</param>
    /// <exception cref="InvalidDataException">A palette symbol was repeated or a pixel uses an undefined symbol.</exception>
    private static void DecodeMultiByte(ref XpmText reader, in XpmHeader header, scoped Span<byte> destination)
    {
        var colors = new Dictionary<ReadOnlyMemory<byte>, uint>(XpmSymbolComparer.Instance);
        var palette = colors.GetAlternateLookup<ReadOnlySpan<byte>>();
        for (var index = 0; index < header.ColorCount; index++)
        {
            var color = ReadPaletteRecord(ref reader, header.SymbolLength);
            if (!palette.TryAdd(color[..header.SymbolLength], XpmColors.Read(color[header.SymbolLength..])))
            {
                throw new InvalidDataException("The XPM palette repeats a symbol.");
            }
        }

        for (var row = 0; row < header.Size.Height; row++)
        {
            var symbols = ReadPixelRow(ref reader, header.RowLength);
            for (var offset = 0; offset < symbols.Length; offset += header.SymbolLength)
            {
                if (!palette.TryGetValue(symbols.Slice(offset, header.SymbolLength), out var color))
                {
                    throw new InvalidDataException("An XPM pixel uses an undefined symbol.");
                }

                BinaryPrimitives.WriteUInt32LittleEndian(destination, color);
                destination = destination[ImageSize.PixelBytes..];
            }
        }
    }

    /// <summary>Reads a palette record with at least one field after its symbol.</summary>
    /// <param name="reader">The text reader.</param>
    /// <param name="symbolLength">The bytes in one symbol.</param>
    /// <returns>The next palette record.</returns>
    /// <exception cref="InvalidDataException">The palette record is too short for a symbol and color.</exception>
    private static ReadOnlySpan<byte> ReadPaletteRecord(ref XpmText reader, int symbolLength)
    {
        var record = reader.Read();
        return record.Length > symbolLength && record[symbolLength] is (byte)' ' or (byte)'\t'
            ? record
            : throw new InvalidDataException("An XPM palette row is missing its color fields.");
    }

    /// <summary>Reads one complete row of fixed-width symbols.</summary>
    /// <param name="reader">The text reader.</param>
    /// <param name="expectedLength">The number of bytes in one row.</param>
    /// <returns>The complete row.</returns>
    /// <exception cref="InvalidDataException">The pixel row has the wrong width.</exception>
    private static ReadOnlySpan<byte> ReadPixelRow(ref XpmText reader, int expectedLength)
    {
        var row = reader.Read();
        return row.Length == expectedLength ? row : throw new InvalidDataException("An XPM pixel row has the wrong width.");
    }

    /// <summary>Skips extension records up to their required end marker.</summary>
    /// <param name="reader">The text reader following the image rows.</param>
    /// <exception cref="InvalidDataException">The extensions section does not have a named first entry.</exception>
    private static void ReadExtensions(ref XpmText reader)
    {
        var first = reader.Read();
        if (!XpmWords.Take(ref first).SequenceEqual("XPMEXT"u8) || XpmWords.Take(ref first).IsEmpty)
        {
            throw new InvalidDataException("The declared XPM extensions are missing.");
        }

        while (true)
        {
            if (reader.Read().Trim(" \t"u8).SequenceEqual("XPMENDEXT"u8))
            {
                return;
            }
        }
    }
}
