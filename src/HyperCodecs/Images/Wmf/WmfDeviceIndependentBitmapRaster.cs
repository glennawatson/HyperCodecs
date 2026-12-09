// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Bmp;

namespace HyperCodecs.Images.Wmf;

/// <summary>Copies or stretches a validated WMF bitmap into the clipped raster.</summary>
internal static class WmfDeviceIndependentBitmapRaster
{
    /// <summary>The scanline alignment mask for BI_RGB.</summary>
    private const int RowAlignmentMask = sizeof(uint) - 1;

    /// <summary>The maximum number of scaled samples between cancellation checks.</summary>
    private const int PollInterval = 4096;

    /// <summary>Applies the destination mapping, clipping, and bitmap row order.</summary>
    /// <param name="canvas">The caller-owned raster and work budget.</param>
    /// <param name="context">The mapping and active clipping rectangle.</param>
    /// <param name="destination">The rectangle in logical coordinates.</param>
    /// <param name="pixels">The packed and DWORD-aligned source rows.</param>
    /// <param name="header">The validated direct-colour bitmap layout.</param>
    /// <exception cref="InvalidDataException">The bitmap does not contain exactly its declared rows.</exception>
    internal static void Draw(scoped ref WmfCanvas canvas, in WmfContext context, WmfBounds destination, scoped ReadOnlySpan<byte> pixels, in BmpHeader header)
    {
        var sampleBytes = header.BitsPerPixel == BmpHeader.DoubleWordDepth ? ImageSize.PixelBytes : BmpBlueGreenRedRows.BlueGreenRedBytes;
        var stride = ((header.Size.Width * sampleBytes) + RowAlignmentMask) & ~RowAlignmentMask;
        if ((long)stride * header.Size.Height != pixels.Length)
        {
            throw new InvalidDataException("The WMF bitmap pixel data does not match the declared dimensions.");
        }

        var viewport = MapDestination(in context, destination);
        var visible = viewport.Visible;
        if (visible.IsEmpty)
        {
            return;
        }

        var reverseSourceRows = header.TopDown ? viewport.FlipY : !viewport.FlipY;
        for (var y = visible.Top; y < visible.Bottom; y++)
        {
            var row = ScaleIndex(y - viewport.Bounds.Top, viewport.Bounds.Height, header.Size.Height, reverseSourceRows);
            DrawRow(ref canvas, in viewport, y, pixels.Slice(row * stride, stride), header.Size.Width, sampleBytes);
        }
    }

    /// <summary>Maps both destination corners so reflections retain their direction.</summary>
    /// <param name="context">The mapping and clipping rectangle.</param>
    /// <param name="destination">The destination in logical coordinates.</param>
    /// <returns>The orientation and visible bounds of the transfer.</returns>
    private static Viewport MapDestination(in WmfContext context, WmfBounds destination)
    {
        WmfPoint first = new(destination.Left, destination.Top);
        WmfPoint last = new(destination.Right, destination.Bottom);
        var start = context.Mapping.Map(first);
        var end = context.Mapping.Map(last);
        var bounds = new WmfBounds(Math.Min(start.X, end.X), Math.Min(start.Y, end.Y), Math.Max(start.X, end.X), Math.Max(start.Y, end.Y));
        return new(bounds, bounds.Intersect(context.Clip), end.X < start.X, end.Y < start.Y);
    }

    /// <summary>Copies an unchanged row or resamples it without temporary storage.</summary>
    /// <param name="canvas">The caller-owned raster and work budget.</param>
    /// <param name="viewport">The mapped rectangle and its visible portion.</param>
    /// <param name="y">The raster row.</param>
    /// <param name="samples">The source row including any padding.</param>
    /// <param name="sourceWidth">The source row width in pixels.</param>
    /// <param name="sampleBytes">The number of bytes per stored sample.</param>
    private static void DrawRow(scoped ref WmfCanvas canvas, in Viewport viewport, int y, scoped ReadOnlySpan<byte> samples, int sourceWidth, int sampleBytes)
    {
        var visible = viewport.Visible;
        var bounds = viewport.Bounds;
        if (!viewport.FlipX && bounds.Width == sourceWidth)
        {
            canvas.CopyDeviceIndependentBitmapRun(visible.Left, y, samples.Slice((visible.Left - bounds.Left) * sampleBytes, visible.Width * sampleBytes), sampleBytes);
            return;
        }

        for (var block = visible.Left; block < visible.Right; block += PollInterval)
        {
            var end = Math.Min(block + PollInterval, visible.Right);
            canvas.Spend(end - block);
            for (var x = block; x < end; x++)
            {
                var sample = ScaleIndex(x - bounds.Left, bounds.Width, sourceWidth, viewport.FlipX);
                canvas.SetPixel(x, y, BmpPalette.ReadBlueGreenRed(samples[(sample * sampleBytes)..]));
            }
        }
    }

    /// <summary>Finds the nearest source index without overflowing when the target extent is large.</summary>
    /// <param name="index">The destination coordinate relative to the transfer rectangle.</param>
    /// <param name="targetExtent">The size of the destination axis.</param>
    /// <param name="sourceExtent">The size of the source axis.</param>
    /// <param name="flip">Whether the source is traversed in reverse.</param>
    /// <returns>The chosen source index.</returns>
    private static int ScaleIndex(int index, int targetExtent, int sourceExtent, bool flip)
    {
        var sample = (int)(((long)index * sourceExtent) / targetExtent);
        return flip ? sourceExtent - 1 - sample : sample;
    }

    /// <summary>A mapped bitmap transfer and the portion visible on the raster.</summary>
    /// <param name="Bounds">The entire mapped destination.</param>
    /// <param name="Visible">The intersection with the active clip.</param>
    /// <param name="FlipX">Whether the source is mirrored horizontally.</param>
    /// <param name="FlipY">Whether the source is mirrored vertically.</param>
    private readonly record struct Viewport(WmfBounds Bounds, WmfBounds Visible, bool FlipX, bool FlipY);
}
