// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Images.Pict;

/// <summary>Streams one CopyBits raster operation into the QuickDraw destination.</summary>
internal static class PictBitmaps
{
    /// <summary>The first bitmap operation code, for uncompressed bitmap rectangles.</summary>
    internal const ushort BitsRectangle = 0x90;

    /// <summary>The number of bits carried by one encoded byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The maximum color table size for an eight-bit pixel.</summary>
    private const int PaletteCapacity = 256;

    /// <summary>The first row stride eligible for PackBits encoding.</summary>
    private const int PackBitsMinimumStride = 8;

    /// <summary>The first row stride that uses a two-byte packed length.</summary>
    private const int WordCountMinimumStride = 251;

    /// <summary>The channel count of RGB and the stride of unpacked 24-bit samples.</summary>
    private const int RedGreenBlueBytes = 3;

    /// <summary>The pixel width of QuickDraw's RGB555 layout.</summary>
    private const int RedGreenBlueWordBits = 16;

    /// <summary>The width of each color channel in an RGB555 word.</summary>
    private const int RedGreenBlueWordComponentBits = 5;

    /// <summary>The pixel width of QuickDraw's ARGB and padded RGB layouts.</summary>
    private const int AlphaRedGreenBlueBits = 32;

    /// <summary>The PixMap type for pixels representing components rather than indices.</summary>
    private const int DirectPixelType = 16;

    /// <summary>The source-copy mode requesting palette reduction on indexed displays.</summary>
    private const int DitherCopy = 64;

    /// <summary>The row-word bit distinguishing a PixMap from a BitMap.</summary>
    private const int PixelMapFlag = 0x8000;

    /// <summary>Selects the stride without either high flag bit.</summary>
    private const int RowBytesMask = 0x3FFF;

    /// <summary>The QuickDraw operation code for uncompressed BitMaps or PixMaps with a region mask.</summary>
    private const ushort BitsRegion = 0x91;

    /// <summary>The QuickDraw operation code for direct-color PixMap rectangles.</summary>
    private const ushort DirectBitsRectangle = 0x9A;

    /// <summary>The QuickDraw operation code for direct-color PixMaps with a region mask.</summary>
    private const ushort DirectBitsRegion = 0x9B;

    /// <summary>Clears the packed and masked flags of a monochrome or indexed bitmap operation code.</summary>
    private const int IndexedOperationCodeMask = 0xFFF6;

    /// <summary>Clears the masked flag of a direct bitmap operation code.</summary>
    private const int DirectOperationCodeMask = 0xFFFE;

    /// <summary>The packType value for unpadded RGB triplets.</summary>
    private const int RemovePixelPadding = 2;

    /// <summary>The packType value for word runs.</summary>
    private const int PackRedGreenBlueWords = 3;

    /// <summary>The packType value for component plane runs.</summary>
    private const int PackComponents = 4;

    /// <summary>The indexed-pixel depth allowing four values.</summary>
    private const int PairBits = 2;

    /// <summary>The indexed-pixel depth allowing sixteen values.</summary>
    private const int NibbleBits = 4;

    /// <summary>Recognizes bitmap operation codes, including direct pixels in version 2.</summary>
    /// <param name="operationCode">The possible CopyBits operation code.</param>
    /// <param name="versionTwo">Whether DirectBits is permitted.</param>
    /// <returns>Whether the operation code starts a bitmap payload.</returns>
    internal static bool Matches(ushort operationCode, bool versionTwo) =>
        (operationCode & IndexedOperationCodeMask) == BitsRectangle || (versionTwo && (operationCode & DirectOperationCodeMask) == DirectBitsRectangle);

    /// <summary>Decodes one CopyBits operation code and applies its clipping mask.</summary>
    /// <param name="operationCode">The selected bitmap operation code.</param>
    /// <param name="reader">The reader positioned at the start of the operation code payload.</param>
    /// <param name="canvas">The current ports, colors and output.</param>
    /// <param name="versionTwo">Whether the operation code can be followed by a PixMap.</param>
    internal static void Play(ushort operationCode, ref PictReader reader, ref PictCanvas canvas, bool versionTwo)
    {
        var map = ReadMap(operationCode, ref reader, versionTwo);
        Span<uint> palette = stackalloc uint[PaletteCapacity];
        ReadColors(ref reader, ref canvas, map, palette);
        var area = ReadArea(operationCode, ref reader, ref canvas, map.Bounds);
        var scratch = map.IsPacked ? ArrayPool<byte>.Shared.Rent(map.DecodedBytes) : null;
        try
        {
            ReadRows(ref reader, ref canvas, map, area, palette, scratch.AsSpan(0, map.IsPacked ? map.DecodedBytes : 0));
        }
        finally
        {
            if (scratch is not null)
            {
                ArrayPool<byte>.Shared.Return(scratch);
            }
        }
    }

    /// <summary>Reads a bitmap header, validates its bounds and selects a row decoder.</summary>
    /// <param name="operationCode">The operation code identifying the stored bitmap variant.</param>
    /// <param name="reader">The input reader at the beginning of the bitmap header.</param>
    /// <param name="versionTwo">Whether the picture can declare a PixMap.</param>
    /// <returns>The geometry and storage layout of the source raster.</returns>
    /// <exception cref="InvalidDataException">A DirectBits record does not contain a PixMap.</exception>
    private static Map ReadMap(ushort operationCode, ref PictReader reader, bool versionTwo)
    {
        var direct = operationCode is DirectBitsRectangle or DirectBitsRegion;
        if (direct)
        {
            // DirectBits is the only bitmap operation code that stores the PixMap baseAddr placeholder.
            reader.Skip(sizeof(uint));
        }

        var rowWord = reader.ReadWord();
        var stride = rowWord & RowBytesMask;
        var bounds = reader.ReadRectangle();
        var pixelMap = versionTwo && (rowWord & PixelMapFlag) != 0;
        if (direct && !pixelMap)
        {
            throw new InvalidDataException("A PICT DirectBits record must contain a PixMap.");
        }

        var format = pixelMap ? ReadFormat(ref reader) : new Format(0, 0, 1, 1, 1);
        ValidateMap(format, bounds, stride, direct);
        var packing = GetPacking(format, stride, operationCode, direct);
        return new(bounds, stride, packing, format.Bits, format.Components, pixelMap && !direct);
    }

    /// <summary>Reads the format fields following a PixMap's bounds.</summary>
    /// <param name="reader">The input reader after the bounds rectangle.</param>
    /// <returns>The described pixel format.</returns>
    private static Format ReadFormat(ref PictReader reader)
    {
        reader.Skip(sizeof(ushort));
        var packing = reader.ReadWord();
        reader.Skip(sizeof(uint) * RedGreenBlueBytes);
        var format = new Format(packing, reader.ReadWord(), reader.ReadWord(), reader.ReadWord(), reader.ReadWord());
        reader.Skip(sizeof(uint) * RedGreenBlueBytes);
        return format;
    }

    /// <summary>Checks a raster layout before its pixels can address a row.</summary>
    /// <param name="format">The declared pixel layout.</param>
    /// <param name="bounds">The bounds in source coordinates.</param>
    /// <param name="stride">The number of bytes per unpacked source row.</param>
    /// <param name="direct">Whether pixels store channels instead of palette indices.</param>
    /// <exception cref="InvalidDataException">The row stride does not cover the pixel bounds.</exception>
    /// <exception cref="NotSupportedException">The indexed layout is not supported.</exception>
    private static void ValidateMap(Format format, PictRectangle bounds, int stride, bool direct)
    {
        if (bounds.IsEmpty || stride <= 0 || stride * ByteBits < bounds.Width * format.Bits)
        {
            throw new InvalidDataException("The PICT raster stride cannot hold its pixel bounds.");
        }

        if (direct)
        {
            ValidateDirect(format, stride);
        }
        else if (!IsIndexedLayout(format))
        {
            throw new NotSupportedException("The indexed PICT pixel format is not supported.");
        }
    }

    /// <summary>Checks the layouts that address a QuickDraw color table.</summary>
    /// <param name="format">The declared indexed-pixel layout.</param>
    /// <returns>Whether the source uses one supported, tightly packed palette index per pixel.</returns>
    private static bool IsIndexedLayout(Format format) =>
        format.Type == 0 && format.Bits is 1 or PairBits or NibbleBits or ByteBits
        && format.Components == 1 && format.ComponentBits == format.Bits && format.Packing == 0;

    /// <summary>Checks the supported combination of pixel widths, components and packing schemes.</summary>
    /// <param name="format">The declared direct-color layout.</param>
    /// <param name="stride">The row stride in bytes.</param>
    /// <exception cref="NotSupportedException">The direct-color format is not supported.</exception>
    private static void ValidateDirect(Format format, int stride)
    {
        if (format.Type != DirectPixelType || !HasSupportedDirectLayout(format, stride))
        {
            throw new NotSupportedException("The direct PICT pixel format is not supported.");
        }
    }

    /// <summary>Checks the layout and alignment of direct-color samples.</summary>
    /// <param name="format">The declared direct-color format.</param>
    /// <param name="stride">The row stride in bytes.</param>
    /// <returns>Whether the pixel layout and packing match.</returns>
    private static bool HasSupportedDirectLayout(Format format, int stride) => format.Bits switch
    {
        RedGreenBlueWordBits => IsRedGreenBlueWordLayout(format, stride),
        AlphaRedGreenBlueBits => IsAlphaRedGreenBlueLayout(format, stride),
        _ => false,
    };

    /// <summary>Checks that a direct word stores three five-bit color channels.</summary>
    /// <param name="format">The declared direct-color format.</param>
    /// <param name="stride">The row stride in bytes.</param>
    /// <returns>Whether rows are word-aligned and use a compatible packing scheme.</returns>
    private static bool IsRedGreenBlueWordLayout(Format format, int stride) =>
        format.Components == RedGreenBlueBytes && format.ComponentBits == RedGreenBlueWordComponentBits
        && format.Packing is 0 or 1 or PackRedGreenBlueWords && stride % sizeof(ushort) == 0;

    /// <summary>Checks that a direct long stores RGB or ARGB byte samples.</summary>
    /// <param name="format">The declared direct-color format.</param>
    /// <param name="stride">The row stride in bytes.</param>
    /// <returns>Whether rows are long-aligned and use a compatible packing scheme.</returns>
    private static bool IsAlphaRedGreenBlueLayout(Format format, int stride) =>
        format.Components is RedGreenBlueBytes or ImageSize.PixelBytes && format.ComponentBits == ByteBits
        && format.Packing is 0 or 1 or RemovePixelPadding or PackComponents && stride % ImageSize.PixelBytes == 0;

    /// <summary>Selects raw rows or the appropriate PackBits sample layout.</summary>
    /// <param name="format">The declared pixel format.</param>
    /// <param name="stride">The row stride before compression.</param>
    /// <param name="operationCode">The bitmap operation code that selected the layout.</param>
    /// <param name="direct">Whether the pixel map has explicit direct-color packing.</param>
    /// <returns>The stored row layout.</returns>
    private static PictPacking GetPacking(Format format, int stride, ushort operationCode, bool direct)
    {
        if (stride < PackBitsMinimumStride || operationCode is BitsRectangle or BitsRegion)
        {
            return PictPacking.Raw;
        }

        return direct ? GetDirectPacking(format) : PictPacking.Bytes;
    }

    /// <summary>Selects the direct-pixel packing, including QuickDraw's defaults.</summary>
    /// <param name="format">The validated direct-color pixel format.</param>
    /// <returns>The stored row layout.</returns>
    private static PictPacking GetDirectPacking(Format format) => format.Packing switch
    {
        1 => PictPacking.Raw,
        RemovePixelPadding => PictPacking.RedGreenBlue,
        PackRedGreenBlueWords => PictPacking.Words,
        PackComponents => PictPacking.Planes,
        _ => format.Bits == RedGreenBlueWordBits ? PictPacking.Words : PictPacking.Planes,
    };

    /// <summary>Builds a palette with zero marking indices missing from the file.</summary>
    /// <param name="reader">The input reader before the optional ColorTable.</param>
    /// <param name="canvas">The graphics port colors used by monochrome BitMaps.</param>
    /// <param name="map">The layout and palette capacity.</param>
    /// <param name="colors">Scratch space indexed by the source pixel values.</param>
    /// <exception cref="InvalidDataException">The table is oversized or contains invalid or repeated indices.</exception>
    private static void ReadColors(ref PictReader reader, ref PictCanvas canvas, in Map map, scoped Span<uint> colors)
    {
        if (!map.HasPalette)
        {
            colors[0] = canvas.Background;
            colors[1] = canvas.Foreground;
            return;
        }

        colors.Clear();
        reader.Skip(sizeof(uint));
        var flags = reader.ReadWord();
        var entries = reader.ReadWord() + 1;
        var paletteSize = 1 << map.Bits;
        if (entries > paletteSize)
        {
            throw new InvalidDataException("The PICT color table has too many entries.");
        }

        for (var i = 0; i < entries; i++)
        {
            var index = reader.ReadWord();
            var address = (flags & PixelMapFlag) != 0 ? i : index;
            if (address >= paletteSize || colors[address] != 0)
            {
                throw new InvalidDataException("Invalid PICT color table index.");
            }

            colors[address] = reader.ReadRedGreenBlue();
        }
    }

    /// <summary>Finds the source crop and the destination after both clips are applied.</summary>
    /// <param name="operationCode">The bitmap operation code that indicates whether there is an explicit mask.</param>
    /// <param name="reader">The reader at the source rectangle.</param>
    /// <param name="canvas">The canvas and graphics port clip.</param>
    /// <param name="bounds">The bounds of the decoded bitmap.</param>
    /// <returns>The validated source, target and visible rectangles.</returns>
    /// <exception cref="NotSupportedException">The transfer mode is neither srcCopy nor ditherCopy.</exception>
    /// <exception cref="InvalidDataException">The source rectangle is empty or extends beyond the pixel map.</exception>
    private static Area ReadArea(ushort operationCode, ref PictReader reader, ref PictCanvas canvas, PictRectangle bounds)
    {
        var source = reader.ReadRectangle();
        var target = reader.ReadRectangle();
        var transfer = reader.ReadWord();
        if (transfer is not (0 or DitherCopy))
        {
            throw new NotSupportedException("Only srcCopy and ditherCopy PICT bitmap modes are supported.");
        }

        if (source.IsEmpty || source.Intersect(bounds) != source)
        {
            throw new InvalidDataException("The PICT source rectangle lies outside the pixel map.");
        }

        var visible = target.Intersect(canvas.Clip);
        if ((operationCode & 1) != 0)
        {
            visible = visible.Intersect(reader.ReadRectangleRegion());
        }

        return new(source, target, visible);
    }

    /// <summary>Processes every stored row, even when part of the raster is clipped out.</summary>
    /// <param name="reader">The reader at the first scan line.</param>
    /// <param name="canvas">The cancelable destination.</param>
    /// <param name="map">The source pixel layout.</param>
    /// <param name="area">The rectangles used by the copy operation.</param>
    /// <param name="palette">The indexed colors or monochrome foreground and background.</param>
    /// <param name="scratch">The full decoded row buffer for PackBits, or an empty span.</param>
    private static void ReadRows(
        ref PictReader reader,
        ref PictCanvas canvas,
        in Map map,
        in Area area,
        scoped ReadOnlySpan<uint> palette,
        scoped Span<byte> scratch)
    {
        for (var y = map.Bounds.Top; y < map.Bounds.Bottom; y++)
        {
            canvas.CancellationToken.ThrowIfCancellationRequested();
            if (map.IsPacked)
            {
                var length = map.Stride >= WordCountMinimumStride ? reader.ReadWord() : reader.ReadByte();
                PictPackBits.Unpack(reader.Read(length), scratch, map.Packing == PictPacking.Words ? sizeof(ushort) : 1);
                TransferRow(ref canvas, map, area, y, palette, scratch);
            }
            else
            {
                TransferRow(ref canvas, map, area, y, palette, reader.Read(map.DecodedBytes));
            }
        }
    }

    /// <summary>Maps a source scan line to its visible destination rows.</summary>
    /// <param name="canvas">The cancelable destination.</param>
    /// <param name="map">The source pixel layout.</param>
    /// <param name="area">The rectangles used by the copy operation.</param>
    /// <param name="sourceY">The QuickDraw coordinate of the input scan line.</param>
    /// <param name="palette">The indexed colors or monochrome foreground and background.</param>
    /// <param name="row">The decoded input scan line.</param>
    private static void TransferRow(
        ref PictCanvas canvas,
        in Map map,
        in Area area,
        int sourceY,
        scoped ReadOnlySpan<uint> palette,
        scoped ReadOnlySpan<byte> row)
    {
        if (area.Visible.IsEmpty || sourceY < area.Source.Top || sourceY >= area.Source.Bottom)
        {
            return;
        }

        // Select every destination row that maps back to this source row, without buffering the image.
        var first = DestinationEdge(sourceY - area.Source.Top, area.Source.Height, area.Target.Height) + area.Target.Top;
        var last = DestinationEdge(sourceY - area.Source.Top + 1, area.Source.Height, area.Target.Height) + area.Target.Top;
        for (var y = Math.Max(first, area.Visible.Top); y < Math.Min(last, area.Visible.Bottom); y++)
        {
            canvas.CancellationToken.ThrowIfCancellationRequested();
            CopyPixels(map, area, palette, row, canvas.GetRow(y), canvas.Frame.Left);
        }
    }

    /// <summary>Computes a destination row boundary using ceiling division.</summary>
    /// <param name="sourceEdge">The row boundary relative to the source crop.</param>
    /// <param name="sourceLength">The source crop height.</param>
    /// <param name="targetLength">The destination rectangle height.</param>
    /// <returns>The row boundary relative to the destination rectangle.</returns>
    private static int DestinationEdge(int sourceEdge, int sourceLength, int targetLength) =>
        (int)((((long)sourceEdge * targetLength) + sourceLength - 1) / sourceLength);

    /// <summary>Samples the visible columns of a scan line using nearest-neighbour scaling.</summary>
    /// <param name="map">The source pixel layout.</param>
    /// <param name="area">The rectangles used by the copy operation.</param>
    /// <param name="palette">The indexed colors or monochrome foreground and background.</param>
    /// <param name="source">The decoded input scan line.</param>
    /// <param name="target">The writable RGBA output row.</param>
    /// <param name="frameLeft">The QuickDraw coordinate of the first output pixel.</param>
    private static void CopyPixels(
        in Map map,
        in Area area,
        ReadOnlySpan<uint> palette,
        ReadOnlySpan<byte> source,
        Span<byte> target,
        int frameLeft)
    {
        if (map.Packing == PictPacking.Planes && area.Source.Width == area.Target.Width)
        {
            CopyPlanes(map, area, source, target, frameLeft);
            return;
        }

        for (var x = area.Visible.Left; x < area.Visible.Right; x++)
        {
            var sourceX = (int)(((long)(x - area.Target.Left) * area.Source.Width) / area.Target.Width)
                + area.Source.Left - map.Bounds.Left;
            var color = ReadPixel(map, palette, source, sourceX);
            BinaryPrimitives.WriteUInt32LittleEndian(target[((x - frameLeft) * ImageSize.PixelBytes)..], color);
        }
    }

    /// <summary>Copies a horizontally unscaled planar row after cropping and clipping.</summary>
    /// <param name="map">The planar pixel layout.</param>
    /// <param name="area">The rectangles used by the copy operation.</param>
    /// <param name="source">The decoded component planes for this row.</param>
    /// <param name="target">The writable RGBA output row.</param>
    /// <param name="frameLeft">The QuickDraw coordinate of the first output pixel.</param>
    private static void CopyPlanes(in Map map, in Area area, ReadOnlySpan<byte> source, Span<byte> target, int frameLeft)
    {
        const int bluePlane = 2;
        var stride = map.Stride / ImageSize.PixelBytes;
        var first = area.Source.Left - map.Bounds.Left + area.Visible.Left - area.Target.Left;
        var width = area.Visible.Width;
        var alpha = map.Components == ImageSize.PixelBytes ? source.Slice(first, width) : ReadOnlySpan<byte>.Empty;
        var red = first + ((map.Components - RedGreenBlueBytes) * stride);
        PictPixelPlanes.Copy(
            source.Slice(red, width),
            source.Slice(red + stride, width),
            source.Slice(red + (stride * bluePlane), width),
            alpha,
            target[((area.Visible.Left - frameLeft) * ImageSize.PixelBytes)..]);
    }

    /// <summary>Converts one source pixel to a packed RGBA word.</summary>
    /// <param name="map">The source pixel layout.</param>
    /// <param name="palette">The indexed colors or monochrome foreground and background.</param>
    /// <param name="row">The decoded input scan line.</param>
    /// <param name="x">The column within the source bounds.</param>
    /// <returns>The color in little-endian byte order.</returns>
    private static uint ReadPixel(in Map map, ReadOnlySpan<uint> palette, ReadOnlySpan<byte> row, int x)
    {
        switch (map.Bits)
        {
            case RedGreenBlueWordBits:
            {
                return PictColor.FromRedGreenBlue555(BinaryPrimitives.ReadUInt16BigEndian(row[(x * sizeof(ushort))..]));
            }

            case AlphaRedGreenBlueBits:
            {
                return ReadDirect32(map, row, x);
            }

            default:
            {
                return ReadIndex(map.Bits, palette, row, x);
            }
        }
    }

    /// <summary>Reads an indexed or monochrome sample, most significant bit first.</summary>
    /// <param name="bits">The source bit depth.</param>
    /// <param name="palette">The indexed colors or monochrome foreground and background.</param>
    /// <param name="row">The decoded input scan line.</param>
    /// <param name="x">The column within the source bounds.</param>
    /// <returns>The indexed color.</returns>
    /// <exception cref="InvalidDataException">The selected index has no palette entry.</exception>
    private static uint ReadIndex(int bits, ReadOnlySpan<uint> palette, ReadOnlySpan<byte> row, int x)
    {
        var bitOffset = x * bits;
        var color = palette[(row[bitOffset / ByteBits] >> (ByteBits - (bitOffset % ByteBits) - bits)) & ((1 << bits) - 1)];
        return color != 0 ? color : throw new InvalidDataException("A PICT pixel refers to a missing color.");
    }

    /// <summary>Reads one RGB or ARGB sample from an interleaved or planar scan line.</summary>
    /// <param name="map">The source pixel layout.</param>
    /// <param name="row">The decoded input scan line.</param>
    /// <param name="x">The column within the source bounds.</param>
    /// <returns>The sample in little-endian RGBA order.</returns>
    private static uint ReadDirect32(in Map map, ReadOnlySpan<byte> row, int x)
    {
        const int blueIndex = 2;
        switch (map.Packing)
        {
            case PictPacking.RedGreenBlue:
            {
                var pixel = row[(x * RedGreenBlueBytes)..];
                return PictColor.Pack(pixel[0], pixel[1], pixel[blueIndex]);
            }

            case PictPacking.Planes:
            {
                var stride = map.Stride / ImageSize.PixelBytes;
                var alpha = map.Components == ImageSize.PixelBytes ? row[x] : byte.MaxValue;
                var red = x + ((map.Components - RedGreenBlueBytes) * stride);
                return PictColor.Pack(row[red], row[red + stride], row[red + (stride * blueIndex)], alpha);
            }

            default:
            {
                var pixel = row[(x * ImageSize.PixelBytes)..];
                var alpha = map.Components == ImageSize.PixelBytes ? pixel[0] : byte.MaxValue;
                return PictColor.Pack(pixel[1], pixel[blueIndex], pixel[RedGreenBlueBytes], alpha);
            }
        }
    }

    /// <summary>The relevant QuickDraw fields describing a source pixel.</summary>
    /// <param name="Packing">The packing selector stored by QuickDraw.</param>
    /// <param name="Type">Whether pixels are direct or indexed.</param>
    /// <param name="Bits">The number of bits per source pixel.</param>
    /// <param name="Components">The number of samples per pixel.</param>
    /// <param name="ComponentBits">The number of bits in a sample.</param>
    private readonly record struct Format(int Packing, int Type, int Bits, int Components, int ComponentBits);

    /// <summary>The rectangles used by one CopyBits operation.</summary>
    /// <param name="Source">The crop in the source raster.</param>
    /// <param name="Target">The full destination rectangle before clipping.</param>
    /// <param name="Visible">The destination rectangle after both clips are applied.</param>
    private readonly record struct Area(PictRectangle Source, PictRectangle Target, PictRectangle Visible);

    /// <summary>A validated source raster layout.</summary>
    /// <param name="Bounds">The pixel map bounds in source coordinates.</param>
    /// <param name="Stride">The byte count of an unpacked source row.</param>
    /// <param name="Packing">The row layout stored in the resource.</param>
    /// <param name="Bits">The source pixel width in bits.</param>
    /// <param name="Components">The number of samples per pixel.</param>
    /// <param name="HasPalette">Whether an indexed ColorTable follows the pixel map.</param>
    private readonly record struct Map(PictRectangle Bounds, int Stride, PictPacking Packing, int Bits, int Components, bool HasPalette)
    {
        /// <summary>Gets a value indicating whether rows use length-prefixed PackBits.</summary>
        internal bool IsPacked => Packing >= PictPacking.Bytes;

        /// <summary>Gets the row size in bytes after any PackBits expansion.</summary>
        internal int DecodedBytes => Packing switch
        {
            PictPacking.RedGreenBlue => RedGreenBlueBytes * (Stride / ImageSize.PixelBytes),
            PictPacking.Planes => Components * (Stride / ImageSize.PixelBytes),
            _ => Stride,
        };
    }
}
