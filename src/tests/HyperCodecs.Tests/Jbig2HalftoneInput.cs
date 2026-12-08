// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Generates original JBIG2 halftone streams and a pixel-by-pixel reference canvas.</summary>
internal static class Jbig2HalftoneInput
{
    /// <summary>The number of bits in one gray-scale byte.</summary>
    internal const int ByteBits = 8;

    /// <summary>The fixed-point grid scale.</summary>
    internal const int Scale = 1 << ByteBits;

    /// <summary>The page payload has four coordinates, flags and a stripe count.</summary>
    private const int PageLength = 19;

    /// <summary>The position of the external combination flags.</summary>
    private const int RegionFlags = sizeof(ulong) + sizeof(ulong);

    /// <summary>The bytes before the entropy stream in a halftone region.</summary>
    private const int HeaderLength = 38;

    /// <summary>The single-reference field with both referenced segments marked retained.</summary>
    private const byte OneReference = 0x23;

    /// <summary>The absolute segment number used for the pattern dictionary.</summary>
    private const byte DictionaryNumber = 2;

    /// <summary>The absolute segment number used for the page information.</summary>
    private const byte PageNumber = 1;

    /// <summary>The absolute segment number used for the halftone region.</summary>
    private const byte HalftoneNumber = 3;

    /// <summary>The segment number for a second, page-local dictionary.</summary>
    private const byte LocalDictionaryNumber = HalftoneNumber + 1;

    /// <summary>The flags shift for the internal composition operator.</summary>
    private const int OperatorShift = 4;

    /// <summary>The number of column offsets for the long implicit arithmetic template.</summary>
    private const short LongOffset = 3;

    /// <summary>The number of column offsets for the short implicit arithmetic template.</summary>
    private const short ShortOffset = 2;

    /// <summary>Creates a synthetic gray-scale image and encodes its dictionary and halftone in their requested entropy forms.</summary>
    /// <param name="options">The grid, canvas, dictionary shape and coding choices.</param>
    /// <param name="token">Cancels fixture generation.</param>
    /// <returns>The bare page and optional globals.</returns>
    internal static Jbig2HalftoneFixture Build(in Jbig2HalftoneInputOptions options, CancellationToken token) => Build(options, false, token);

    /// <summary>Creates a synthetic image with optional reuse of both global and local dictionaries.</summary>
    /// <param name="options">The grid, canvas, dictionary shape and coding choices.</param>
    /// <param name="reuseDictionaries">Whether to draw with a second dictionary and reuse both.</param>
    /// <param name="token">Cancels fixture generation.</param>
    /// <returns>The bare page and optional globals.</returns>
    internal static Jbig2HalftoneFixture Build(in Jbig2HalftoneInputOptions options, bool reuseDictionaries, CancellationToken token)
    {
        var page = new ArrayBufferWriter<byte>();
        Span<byte> header = stackalloc byte[PageLength];
        header.Clear();
        WriteDimensions(header, options.Canvas);
        WriteSegment(page, PageNumber, SegmentPayloads.PageInformation, 1, header, 0);
        var dictionary = MakeDictionary(options, token);
        var globals = new ArrayBufferWriter<byte>();
        WriteSegment(options.Globals ? globals : page, DictionaryNumber, SegmentPayloads.PatternDictionary, options.Globals ? (byte)0 : (byte)1, dictionary, 0);
        var bitmap = MakeRegion(options, token);
        WriteSegment(page, HalftoneNumber, options.RegionType, 1, bitmap, DictionaryNumber);
        if (reuseDictionaries)
        {
            var number = (uint)LocalDictionaryNumber;
            WriteSegment(page, number, SegmentPayloads.PatternDictionary, 1, dictionary, 0);
            number++;
            WriteSegment(page, number, options.RegionType, 1, bitmap, LocalDictionaryNumber);
            number++;
            WriteSegment(page, number, options.RegionType, 1, bitmap, DictionaryNumber);
            number++;
            WriteSegment(page, number, options.RegionType, 1, bitmap, LocalDictionaryNumber);
        }

        return new(page.WrittenSpan.ToArray(), globals.WrittenSpan.ToArray());
    }

    /// <summary>Produces the expected black-one raster with a scalar implementation of the T.88 placement equations.</summary>
    /// <param name="options">The pattern grid, canvas and painter's rules.</param>
    /// <param name="token">Cancels reference generation.</param>
    /// <returns>The independently placed patterns.</returns>
    internal static byte[] Reference(in Jbig2HalftoneInputOptions options, CancellationToken token)
    {
        var size = options.Canvas;
        var stride = BilevelBitmap.GetStride(size.Width);
        var result = new byte[stride * size.Height];
        if (options.Black)
        {
            result.AsSpan().Fill(byte.MaxValue);
            var high = (byte)(byte.MaxValue << ((-size.Width) & (ByteBits - 1)));
            for (var row = 0; row < size.Height; row++)
            {
                result[((row + 1) * stride) - 1] = high;
            }
        }

        for (var row = 0; row < options.Grid.Size.Height; row++)
        {
            token.ThrowIfCancellationRequested();
            for (var column = 0; column < options.Grid.Size.Width; column++)
            {
                var point = Position(options.Grid, column, row);
                Paint(result, options, point, Math.Min(Index(options, column, row), options.Count - 1));
            }
        }

        return result;
    }

    /// <summary>Writes the collective pattern bitmap in doubly modified read or arithmetic form.</summary>
    /// <param name="options">The pattern dimensions and coding.</param>
    /// <param name="token">Cancels bitmap encoding.</param>
    /// <returns>The dictionary payload.</returns>
    private static byte[] MakeDictionary(in Jbig2HalftoneInputOptions options, CancellationToken token)
    {
        const int HeaderSize = 7;
        var size = new ImageSize(options.Pattern.Width * options.Count, options.Pattern.Height);
        var stride = BilevelBitmap.GetStride(size.Width);
        var bitmap = new byte[stride * size.Height];
        for (var row = 0; row < size.Height; row++)
        {
            var output = bitmap.AsSpan(row * stride, stride);
            for (var column = 0; column < size.Width; column++)
            {
                var index = Math.DivRem(column, options.Pattern.Width, out var x);
                BilevelBitmap.Set(output, column, Pixel(index, x, row));
            }
        }

        var result = new ArrayBufferWriter<byte>();
        var header = result.GetSpan(HeaderSize)[..HeaderSize];
        header[0] = options.Arithmetic ? (byte)(options.Template << 1) : SegmentPayloads.ModifiedModifiedReadFlag;
        header[1] = (byte)options.Pattern.Width;
        header[HeaderSize - sizeof(uint) - 1] = (byte)options.Pattern.Height;
        BinaryPrimitives.WriteUInt32BigEndian(header[^sizeof(uint)..], (uint)(options.Count - 1));
        result.Advance(HeaderSize);
        WriteBitmaps(result, bitmap, size, new(options.Arithmetic, options.Template, (short)-options.Pattern.Width, 0), [], token);
        return result.WrittenSpan.ToArray();
    }

    /// <summary>Writes the region header and the Gray-coded planes of the synthetic halftone grid.</summary>
    /// <param name="options">The region, grid and entropy coding settings.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The halftone region payload.</returns>
    private static byte[] MakeRegion(in Jbig2HalftoneInputOptions options, CancellationToken token)
    {
        var output = new ArrayBufferWriter<byte>();
        WriteRegionHeader(output, options);
        var size = options.Grid.Size;
        var stride = BilevelBitmap.GetStride(size.Width);
        var planeLength = stride * size.Height;
        var depth = (sizeof(uint) * ByteBits) - BitOperations.LeadingZeroCount((uint)(options.Count - 1));
        var bitmaps = new byte[planeLength * depth];
        var skip = options.Skip ? new byte[planeLength] : [];
        FillBitplanes(options, bitmaps, skip, planeLength);
        var adaptive = options.Template < ShortOffset ? LongOffset : ShortOffset;
        WriteBitmaps(output, bitmaps, size, new(options.Arithmetic, options.Template, adaptive, -1), skip, token);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Writes the exact size, phase, and orientation fields for the test region.</summary>
    /// <param name="output">The target writer.</param>
    /// <param name="options">The canvas, grid and coding flags to signal.</param>
    private static void WriteRegionHeader(ArrayBufferWriter<byte> output, in Jbig2HalftoneInputOptions options)
    {
        var header = output.GetSpan(HeaderLength)[..HeaderLength];
        header.Clear();
        WriteDimensions(header, options.Canvas);
        var flags = options.Arithmetic ? options.Template << 1 : SegmentPayloads.ModifiedModifiedReadFlag;
        const byte SkipFlag = 0x08;
        const byte BlackFlag = 0x80;
        flags |= options.Operation << OperatorShift;
        flags |= options.Black ? BlackFlag : 0;
        flags |= options.Skip ? SkipFlag : 0;
        header[RegionFlags + 1] = (byte)flags;
        var grid = header[(RegionFlags + sizeof(ushort))..];
        var shape = options.Grid;
        WriteDimensions(grid, shape.Size);
        BinaryPrimitives.WriteInt32BigEndian(grid[sizeof(ulong)..], shape.X);
        BinaryPrimitives.WriteInt32BigEndian(grid[(sizeof(ulong) + sizeof(uint))..], shape.Y);
        BinaryPrimitives.WriteUInt16BigEndian(grid[^sizeof(uint)..], shape.StepX);
        BinaryPrimitives.WriteUInt16BigEndian(grid[^sizeof(ushort)..], shape.StepY);
        output.Advance(HeaderLength);
    }

    /// <summary>Creates Gray-coded packed planes and encodes no sample at a skipped grid cell.</summary>
    /// <param name="options">The generated image parameters.</param>
    /// <param name="bitmaps">The packed Gray planes.</param>
    /// <param name="skip">The optional skip mask.</param>
    /// <param name="planeLength">The packed size of one plane.</param>
    private static void FillBitplanes(in Jbig2HalftoneInputOptions options, Span<byte> bitmaps, Span<byte> skip, int planeLength)
    {
        var size = options.Grid.Size;
        var stride = BilevelBitmap.GetStride(size.Width);
        var depth = bitmaps.Length / planeLength;
        for (var row = 0; row < size.Height; row++)
        {
            for (var column = 0; column < size.Width; column++)
            {
                if (options.Skip && IsOutside(Position(options.Grid, column, row), options.Pattern, options.Canvas))
                {
                    BilevelBitmap.Set(skip.Slice(row * stride, stride), column, 1);
                    continue;
                }

                var index = Index(options, column, row);
                var gray = index ^ (index >> 1);
                for (var plane = 0; plane < depth; plane++)
                {
                    var output = bitmaps.Slice((plane * planeLength) + (row * stride), stride);
                    BilevelBitmap.Set(output, column, (gray >> (depth - 1 - plane)) & 1);
                }
            }
        }
    }

    /// <summary>Encodes all bitplanes into doubly modified read blocks or one continuous MQ stream with a T.88 terminator.</summary>
    /// <param name="output">The segment payload writer.</param>
    /// <param name="bitmaps">The coded values in bitmap order.</param>
    /// <param name="size">The geometry of one packed plane.</param>
    /// <param name="coding">The coding flag and implicit arithmetic template.</param>
    /// <param name="skip">The optional packed zero mask.</param>
    /// <param name="token">Cancels encoding.</param>
    private static void WriteBitmaps(ArrayBufferWriter<byte> output, ReadOnlySpan<byte> bitmaps, ImageSize size, Coding coding, ReadOnlySpan<byte> skip, CancellationToken token)
    {
        if (bitmaps.IsEmpty)
        {
            return;
        }

        var stride = BilevelBitmap.GetStride(size.Width);
        var length = stride * size.Height;
        if (!coding.Arithmetic)
        {
            for (var offset = 0; offset < bitmaps.Length; offset += length)
            {
                CcittFax.EncodeGroup4(bitmaps.Slice(offset, length), size, output, token);
            }

            return;
        }

        Span<short> coordinates = stackalloc short[GenericTemplate.MaximumPixels * sizeof(ushort)];
        var offsets = GenericTemplate.PrepareImplicit(coding.Template, coding.X, coding.Y, coordinates);
        var contexts = new byte[1 << (offsets.Length / sizeof(ushort))];
        const int TemporaryMarkerBytes = 3;
        var scratch = new byte[TemporaryMarkerBytes + (bitmaps.Length * ByteBits * sizeof(ushort))];
        var writer = new Jpeg2000MqWriter(scratch);
        var layout = new WriteLayout(offsets, skip, size, stride, contexts);
        for (var offset = 0; offset < bitmaps.Length; offset += length)
        {
            WritePlane(ref writer, bitmaps.Slice(offset, length), layout, token);
        }

        output.Write(writer.Finish());
        ReadOnlySpan<byte> marker = [0xFF, 0xAC];
        output.Write(marker);
    }

    /// <summary>Codes every non-skipped sample with the prescribed neighbourhood.</summary>
    /// <param name="writer">The continuing MQ stream.</param>
    /// <param name="bitmap">The binary samples of this plane.</param>
    /// <param name="layout">The implicit template, skip mask and probability states.</param>
    /// <param name="token">Cancels encoding.</param>
    private static void WritePlane(scoped ref Jpeg2000MqWriter writer, scoped ReadOnlySpan<byte> bitmap, scoped WriteLayout layout, CancellationToken token)
    {
        var size = layout.Size;
        for (var row = 0; row < size.Height; row++)
        {
            token.ThrowIfCancellationRequested();
            for (var column = 0; column < size.Width; column++)
            {
                if (!layout.Skip.IsEmpty && BilevelBitmap.Get(layout.Skip, layout.Stride, column, row) != 0)
                {
                    continue;
                }

                var context = GenericTemplate.ReadContext(layout.Offsets, bitmap, size.Width, layout.Stride, column, row);
                writer.Write(ref layout.Contexts[context], BilevelBitmap.Get(bitmap, layout.Stride, column, row));
            }
        }
    }

    /// <summary>Writes a sequential segment with an optional byte-sized reference.</summary>
    /// <param name="writer">The stream writer.</param>
    /// <param name="number">The segment's number.</param>
    /// <param name="type">The segment type.</param>
    /// <param name="page">The page association.</param>
    /// <param name="payload">The complete segment payload.</param>
    /// <param name="reference">The referenced dictionary number, or zero for no reference.</param>
    private static void WriteSegment(ArrayBufferWriter<byte> writer, uint number, byte type, byte page, ReadOnlySpan<byte> payload, byte reference)
    {
        var refer = reference != 0;
        const int Fixed = sizeof(ulong) + sizeof(ushort) + 1;
        var size = Fixed + (refer ? 1 : 0);
        var header = writer.GetSpan(size)[..size];
        BinaryPrimitives.WriteUInt32BigEndian(header, number);
        header[sizeof(uint)] = type;
        header[sizeof(uint) + 1] = refer ? OneReference : (byte)0;
        if (refer)
        {
            header[sizeof(uint) + sizeof(ushort)] = reference;
        }

        header[size - sizeof(uint) - 1] = page;
        BinaryPrimitives.WriteUInt32BigEndian(header[^sizeof(uint)..], (uint)payload.Length);
        writer.Advance(size);
        writer.Write(payload);
    }

    /// <summary>Writes both dimensions of an image into a header.</summary>
    /// <param name="target">The header fields.</param>
    /// <param name="size">The visible image dimensions.</param>
    private static void WriteDimensions(Span<byte> target, ImageSize size)
    {
        BinaryPrimitives.WriteUInt32BigEndian(target, (uint)size.Width);
        BinaryPrimitives.WriteUInt32BigEndian(target[sizeof(uint)..], (uint)size.Height);
    }

    /// <summary>Projects a cell onto the region using the fixed-point orientation.</summary>
    /// <param name="grid">The grid dimensions and orientation.</param>
    /// <param name="column">The column of the gray value.</param>
    /// <param name="row">The row of the gray value.</param>
    /// <returns>The signed pixel coordinates.</returns>
    private static Point Position(in Jbig2HalftoneInputGrid grid, int column, int row) => new(
        (grid.X + (column * grid.StepX) + (row * grid.StepY)) >> ByteBits,
        (grid.Y + (row * grid.StepX) - (column * grid.StepY)) >> ByteBits);

    /// <summary>Tests whether a cell's pattern touches the canvas at all.</summary>
    /// <param name="point">The top-left corner of the pattern.</param>
    /// <param name="pattern">The pattern dimensions.</param>
    /// <param name="canvas">The canvas dimensions.</param>
    /// <returns>Whether the two rectangles do not overlap.</returns>
    private static bool IsOutside(Point point, ImageSize pattern, ImageSize canvas) =>
        point.X >= canvas.Width || point.Y >= canvas.Height || point.X + pattern.Width <= 0 || point.Y + pattern.Height <= 0;

    /// <summary>Assigns a reproducible index to a grid coordinate.</summary>
    /// <param name="options">The number of patterns and invalid-value toggle.</param>
    /// <param name="column">The grid column.</param>
    /// <param name="row">The grid row.</param>
    /// <returns>The generated pattern index.</returns>
    private static int Index(in Jbig2HalftoneInputOptions options, int column, int row) => options.InvalidValue ? options.Count : (column + (row * LongOffset)) % options.Count;

    /// <summary>Generates each bit of a synthetic pattern.</summary>
    /// <param name="pattern">The pattern index.</param>
    /// <param name="x">The local column.</param>
    /// <param name="y">The local row.</param>
    /// <returns>One for black and zero for white.</returns>
    private static int Pixel(int pattern, int x, int y) => (pattern >> ((x + y) % ByteBits)) & 1;

    /// <summary>Paints one pattern pixel by pixel as an independent reference for packed composition.</summary>
    /// <param name="result">The output canvas.</param>
    /// <param name="options">The pattern dimensions and operator.</param>
    /// <param name="point">The pattern origin.</param>
    /// <param name="index">The pattern index.</param>
    private static void Paint(Span<byte> result, in Jbig2HalftoneInputOptions options, Point point, int index)
    {
        const int ExclusiveNor = 3;
        var stride = BilevelBitmap.GetStride(options.Canvas.Width);
        for (var y = 0; y < options.Pattern.Height; y++)
        {
            var row = point.Y + y;
            if ((uint)row >= options.Canvas.Height)
            {
                continue;
            }

            for (var x = 0; x < options.Pattern.Width; x++)
            {
                var column = point.X + x;
                if ((uint)column >= options.Canvas.Width)
                {
                    continue;
                }

                var source = Pixel(index, x, y);
                var current = BilevelBitmap.Get(result, stride, column, row);
                var value = options.Operation switch
                {
                    0 => current | source,
                    1 => current & source,
                    PackedRegionRows.ExclusiveOr => current ^ source,
                    ExclusiveNor => 1 ^ current ^ source,
                    _ => source,
                };
                BilevelBitmap.Write(result.Slice(row * stride, stride), column, value != 0);
            }
        }
    }

    /// <summary>The absolute region location of one pattern.</summary>
    /// <param name="X">The horizontal pixel coordinate.</param>
    /// <param name="Y">The vertical pixel coordinate.</param>
    private readonly record struct Point(int X, int Y);

    /// <summary>The entropy coding method and implicit arithmetic adaptive offset.</summary>
    /// <param name="Arithmetic">Whether to use arithmetic coding.</param>
    /// <param name="Template">The template index.</param>
    /// <param name="X">The implicit horizontal adaptive offset.</param>
    /// <param name="Y">The implicit vertical adaptive offset.</param>
    private readonly record struct Coding(bool Arithmetic, int Template, short X, short Y);

    /// <summary>The test encoder layout and its maintained contexts.</summary>
    /// <param name="offsets">The implicit template.</param>
    /// <param name="skip">The optional skip mask.</param>
    /// <param name="size">The packed plane dimensions.</param>
    /// <param name="stride">The plane row stride.</param>
    /// <param name="contexts">The probability states.</param>
    private readonly ref struct WriteLayout(ReadOnlySpan<short> offsets, ReadOnlySpan<byte> skip, ImageSize size, int stride, Span<byte> contexts)
    {
        /// <summary>Gets the implicit template.</summary>
        internal ReadOnlySpan<short> Offsets { get; } = offsets;

        /// <summary>Gets the optional skip mask.</summary>
        internal ReadOnlySpan<byte> Skip { get; } = skip;

        /// <summary>Gets the plane dimensions.</summary>
        internal ImageSize Size { get; } = size;

        /// <summary>Gets the byte count per row.</summary>
        internal int Stride { get; } = stride;

        /// <summary>Gets the mutable probability states.</summary>
        internal Span<byte> Contexts { get; } = contexts;
    }
}
