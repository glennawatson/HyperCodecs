// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Emf;

/// <summary>Replays source-copy transfers from embedded uncompressed device independent bitmap records.</summary>
internal static class EmfDeviceIndependentBitmapTransfer
{
    /// <summary>The offset of the destination location following the record bounds.</summary>
    private const int DestinationOffset = 24;

    /// <summary>The offset of the source location and extent.</summary>
    private const int SourceOffset = 32;

    /// <summary>The first offset and size pair for the bitmap header.</summary>
    private const int HeaderOffset = 48;

    /// <summary>The first offset and size pair for the bitmap pixels.</summary>
    private const int BitsOffset = 56;

    /// <summary>The offset of the device independent bitmap color usage mode.</summary>
    private const int UsageOffset = 64;

    /// <summary>The offset of the raster operation.</summary>
    private const int RasterOffset = 68;

    /// <summary>The offset of the destination size.</summary>
    private const int ExtentOffset = 72;

    /// <summary>The byte count of the record's fixed fields.</summary>
    private const int FixedBytes = 80;

    /// <summary>The raster operation that copies the source bitmap.</summary>
    private const uint SourceCopy = 0x00CC0020;

    /// <summary>The offset from the edge to the middle of a pixel.</summary>
    private const double PixelCenter = 0.5;

    /// <summary>The index of the blue input and output channel.</summary>
    private const int Blue = 2;

    /// <summary>The index of the opaque output channel.</summary>
    private const int Alpha = 3;

    /// <summary>The maximum number of source pixels to copy between cancellation checks.</summary>
    private const int PixelsPerCopy = 4096;

    /// <summary>Swaps the B and R channels of four packed pixels and zeroes their spare bytes.</summary>
    private static readonly Vector128<byte> RedGreenBlueAlphaOrder = Vector128.Create((byte)0x02, 0x01, 0x00, 0x80, 0x06, 0x05, 0x04, 0x80, 0x0A, 0x09, 0x08, 0x80, 0x0E, 0x0D, 0x0C, 0x80);

    /// <summary>Sets the alpha channel of each SIMD output pixel to opaque.</summary>
    private static readonly Vector128<byte> AlphaMask = Vector128.Create((byte)0, 0, 0, 0xFF, 0, 0, 0, 0xFF, 0, 0, 0, 0xFF, 0, 0, 0, 0xFF);

    /// <summary>Copies and scales an RGB bitmap into an axis-aligned destination rectangle.</summary>
    /// <param name="record">The bounded transfer record.</param>
    /// <param name="surface">The output surface.</param>
    /// <param name="state">The active clip and mapping.</param>
    /// <param name="origin">The recorded device origin.</param>
    /// <param name="token">Cancels transfer.</param>
    /// <exception cref="NotSupportedException">The mapped destination is mirrored or empty.</exception>
    internal static void Copy(ReadOnlySpan<byte> record, EmfSurface surface, in EmfDrawingState state, EmfPoint origin, CancellationToken token)
    {
        EmfRecord.Require(record, FixedBytes);
        ValidateMode(record, state.Map);
        var header = ReadPart(record, HeaderOffset);
        var bits = ReadPart(record, BitsOffset);
        var layout = EmfDeviceIndependentBitmapLayout.Read(header, bits.Length);
        var source = ReadSource(record[SourceOffset..], layout);
        var start = EmfShapes.ReadPoint(record[DestinationOffset..], compact: false);
        var extent = EmfShapes.ReadPoint(record[ExtentOffset..], compact: false);
        var first = state.Map.Map(start, origin);
        var last = state.Map.Map(new(start.X + extent.X, start.Y + extent.Y), origin);
        if (last.X <= first.X || last.Y <= first.Y)
        {
            throw new NotSupportedException("Mirrored or empty enhanced metafile DIB destinations are not supported.");
        }

        var transfer = new EmfDeviceIndependentBitmapRegion(source, first, last);
        CopyRows(bits, layout, transfer, surface, state.Clip, token);
    }

    /// <summary>Rejects transfer modes that require a raster operation, palette, or rotated resampling.</summary>
    /// <param name="record">The transfer record.</param>
    /// <param name="map">The active mapping.</param>
    /// <exception cref="NotSupportedException">The transfer is not an axis-aligned RGB source copy.</exception>
    private static void ValidateMode(ReadOnlySpan<byte> record, in EmfMapping map)
    {
        if (EmfRecord.UInt32(record, UsageOffset) != 0 || EmfRecord.UInt32(record, RasterOffset) != SourceCopy
            || map.World.M12 is not 0 || map.World.M21 is not 0)
        {
            throw new NotSupportedException("Only axis-aligned RGB source-copy enhanced metafile DIBs are supported.");
        }
    }

    /// <summary>Reads a complete offset and size pair from the transfer record.</summary>
    /// <param name="record">The enclosing transfer record.</param>
    /// <param name="field">The offset of the pair.</param>
    /// <returns>The bounded payload.</returns>
    /// <exception cref="InvalidDataException">The declared payload does not fit in the record.</exception>
    private static ReadOnlySpan<byte> ReadPart(ReadOnlySpan<byte> record, int field)
    {
        var offset = EmfRecord.UInt32(record, field);
        var length = EmfRecord.UInt32(record, field + sizeof(uint));
        if (offset < FixedBytes || offset > record.Length || length > record.Length - offset)
        {
            throw new InvalidDataException("The enhanced metafile DIB data is out of bounds.");
        }

        return record.Slice((int)offset, (int)length);
    }

    /// <summary>Checks a source rectangle expressed as an origin and a positive size.</summary>
    /// <param name="data">The source coordinates.</param>
    /// <param name="layout">The bitmap dimensions.</param>
    /// <returns>The checked source origin and size in rectangle field order.</returns>
    /// <exception cref="InvalidDataException">The source rectangle is empty or extends outside the bitmap.</exception>
    private static EmfRectangle ReadSource(ReadOnlySpan<byte> data, EmfDeviceIndependentBitmapLayout layout)
    {
        var (x, y, width, height) = EmfRectangle.Read(data);
        if (x < 0 || y < 0 || width <= 0 || height <= 0 || x > layout.Width - width || y > layout.Height - height)
        {
            throw new InvalidDataException("The enhanced metafile DIB source rectangle is out of bounds.");
        }

        return new(x, y, width, height);
    }

    /// <summary>Copies the visible rows, selecting the nearest source pixel for each target centre.</summary>
    /// <param name="bits">The checked bitmap pixel payload.</param>
    /// <param name="layout">The bitmap layout.</param>
    /// <param name="region">The source and destination regions.</param>
    /// <param name="surface">The target surface.</param>
    /// <param name="clip">The exclusive clipping rectangle.</param>
    /// <param name="token">Cancels transfer.</param>
    private static void CopyRows(
        ReadOnlySpan<byte> bits,
        EmfDeviceIndependentBitmapLayout layout,
        in EmfDeviceIndependentBitmapRegion region,
        EmfSurface surface,
        EmfRectangle clip,
        CancellationToken token)
    {
        var firstX = EmfSurface.Boundary(region.First.X, clip.Left, clip.Right);
        var lastX = EmfSurface.Boundary(region.Last.X, clip.Left, clip.Right);
        var firstY = EmfSurface.Boundary(region.First.Y, clip.Top, clip.Bottom);
        var lastY = EmfSurface.Boundary(region.Last.Y, clip.Top, clip.Bottom);
        if (firstX == lastX)
        {
            return;
        }

        var stepX = region.Source.Right / (region.Last.X - region.First.X);
        var stepY = region.Source.Bottom / (region.Last.Y - region.First.Y);
        for (var y = firstY; y < lastY; y++)
        {
            token.ThrowIfCancellationRequested();
            var sourceY = Sample(y, region.First.Y, stepY, region.Source.Bottom);
            var from = layout.Row(bits, region.Source.Top + sourceY);
            var row = from[(region.Source.Left * layout.PixelBytes)..];
            var output = surface.Row(y, firstX, lastX - firstX);
            CopyRow(row, output, layout.PixelBytes, firstX, stepX, region, token);
        }
    }

    /// <summary>Copies one row using consecutive RGB samples when scaling is not needed.</summary>
    /// <param name="source">The source row starting at the source rectangle.</param>
    /// <param name="output">The clipped, packed RGBA output row.</param>
    /// <param name="pixelBytes">The number of bytes in one encoded pixel.</param>
    /// <param name="firstX">The pixel coordinate of the first visible output column.</param>
    /// <param name="step">The source pixels per output pixel.</param>
    /// <param name="region">The source and destination regions.</param>
    /// <param name="token">Cancels transfer.</param>
    private static void CopyRow(ReadOnlySpan<byte> source, Span<byte> output, int pixelBytes, int firstX, double step, in EmfDeviceIndependentBitmapRegion region, CancellationToken token)
    {
        const int RedGreenBlueAlphaBytes = ImageSize.PixelBytes;
        var count = output.Length / RedGreenBlueAlphaBytes;
        var start = Sample(firstX, region.First.X, step, region.Source.Right);
        if (pixelBytes == RedGreenBlueAlphaBytes && step is 1 && count <= region.Source.Right - start)
        {
            CopyBlueGreenRedUnused(source.Slice(start * RedGreenBlueAlphaBytes, output.Length), output, token);
            return;
        }

        for (var x = 0; x < count; x++)
        {
            if ((x & (PixelsPerCopy - 1)) == 0)
            {
                token.ThrowIfCancellationRequested();
            }

            var index = Sample(firstX + x, region.First.X, step, region.Source.Right);
            WritePixel(source[(index * pixelBytes)..], output[(x * RedGreenBlueAlphaBytes)..]);
        }
    }

    /// <summary>Copies consecutive BGRX pixels, with a scalar tail and fallback.</summary>
    /// <param name="source">Exactly one clipped source row of BGRX pixels.</param>
    /// <param name="output">The corresponding RGBA output row.</param>
    /// <param name="token">Cancels transfer.</param>
    private static void CopyBlueGreenRedUnused(ReadOnlySpan<byte> source, Span<byte> output, CancellationToken token)
    {
        const int BytesPerCopy = PixelsPerCopy * ImageSize.PixelBytes;
        while (!source.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var length = Math.Min(source.Length, BytesPerCopy);
            CopyBlueGreenRedUnusedBlock(source[..length], output[..length]);
            source = source[length..];
            output = output[length..];
        }
    }

    /// <summary>Swaps color channels in a bounded block of packed pixels.</summary>
    /// <param name="source">The BGRX input block.</param>
    /// <param name="output">The RGBA output block.</param>
    private static void CopyBlueGreenRedUnusedBlock(ReadOnlySpan<byte> source, Span<byte> output)
    {
        var offset = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            ref var from = ref MemoryMarshal.GetReference(source);
            ref var to = ref MemoryMarshal.GetReference(output);
            for (; offset <= source.Length - Vector128<byte>.Count; offset += Vector128<byte>.Count)
            {
                var pixels = Vector128.LoadUnsafe(ref from, (nuint)offset);
                (Vector128.Shuffle(pixels, RedGreenBlueAlphaOrder) | AlphaMask).StoreUnsafe(ref to, (nuint)offset);
            }
        }

        for (; offset < source.Length; offset += ImageSize.PixelBytes)
        {
            WritePixel(source[offset..], output[offset..]);
        }
    }

    /// <summary>Writes one BGR or BGRX sample, ignoring any reserved alpha byte.</summary>
    /// <param name="source">The encoded color sample.</param>
    /// <param name="output">The RGBA destination.</param>
    private static void WritePixel(ReadOnlySpan<byte> source, Span<byte> output)
    {
        output[0] = source[Blue];
        output[1] = source[1];
        output[Blue] = source[0];
        output[Alpha] = byte.MaxValue;
    }

    /// <summary>Maps a target pixel centre to the nearest source pixel index.</summary>
    /// <param name="coordinate">The target pixel coordinate.</param>
    /// <param name="origin">The transformed edge of the destination.</param>
    /// <param name="step">The source pixels per destination pixel.</param>
    /// <param name="length">The number of source pixels along the axis.</param>
    /// <returns>The source index relative to the source rectangle.</returns>
    private static int Sample(int coordinate, double origin, double step, int length) =>
        (int)Math.Clamp(Math.Floor((coordinate + PixelCenter - origin) * step), 0, length - 1);
}
