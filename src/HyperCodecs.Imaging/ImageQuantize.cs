// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.Intrinsics;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>
/// Reduces an image to a palette of at most 256 colours, for formats such as GIF. A palette is chosen by median cut over a 32-level
/// histogram; pixels are then mapped to it, optionally dithered. Pixels less than half opaque become clear when the image has any,
/// and the rest become opaque. Working memory comes from the shared pool.
/// </summary>
public static class ImageQuantize
{
    /// <summary>The ordered pattern's range for a palette of one colour per cube side, scaled down by the cube root of the count.</summary>
    private const float FullRange = byte.MaxValue;

    /// <summary>The fewest entries a chosen palette may have.</summary>
    private const int SmallestPalette = 2;

    /// <summary>One third, for the cube root of the palette size.</summary>
    private const double Third = 1.0 / 3;

    /// <summary>The error entries of margin in an error row, one at each end.</summary>
    private const int ErrorMargin = 2;

    /// <summary>Chooses a palette for a frame.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="colors">The most entries, from 2 to <see cref="ImagePalette.MaximumCount"/>, counting a clear entry if needed.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>The palette.</returns>
    public static ImagePalette CreatePalette(ImageFrame frame, int colors, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return CreatePalette(frame.Pixels, frame.Layout, colors, cancellationToken);
    }

    /// <summary>Chooses a palette for a premultiplied buffer.</summary>
    /// <param name="pixels">The pixels.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="colors">The most entries, from 2 to <see cref="ImagePalette.MaximumCount"/>, counting a clear entry if needed.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>The palette; an image with no opaque pixels gets one black entry beside its clear entry.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The layout does not fit the buffer, or the count is out of range.</exception>
    public static ImagePalette CreatePalette(ReadOnlySpan<byte> pixels, ImageBufferLayout layout, int colors, CancellationToken cancellationToken)
    {
        FrameLayout.Validate(layout, pixels.Length, nameof(pixels));
        ArgumentOutOfRangeException.ThrowIfLessThan(colors, SmallestPalette);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(colors, ImagePalette.MostEntries);
        var bins = ArrayPool<PaletteBin>.Shared.Rent(PaletteHistogram.Cells);
        var boxes = ArrayPool<PaletteBox>.Shared.Rent(colors);
        try
        {
            var histogram = bins.AsSpan(0, PaletteHistogram.Cells);
            histogram.Clear();
            var hasClear = PaletteHistogram.Count(pixels, layout, histogram, cancellationToken);
            var made = PaletteHistogram.Cut(histogram, boxes.AsSpan(0, colors - (hasClear ? 1 : 0)));
            var words = made == 0 ? [new ImageColor(0, 0, 0, byte.MaxValue).PremultipliedWord] : PaletteHistogram.Colors(histogram, boxes.AsSpan(0, made));
            return new(words, hasClear);
        }
        finally
        {
            ArrayPool<PaletteBin>.Shared.Return(bins);
            ArrayPool<PaletteBox>.Shared.Return(boxes);
        }
    }

    /// <summary>Maps a frame's pixels to a palette, in place.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="palette">The palette.</param>
    /// <param name="dither">How the error is spread.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    public static void Remap(ImageFrame frame, ImagePalette palette, ImageDither dither, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frame);
        Remap(frame.Pixels, frame.Layout, palette, dither, cancellationToken);
    }

    /// <summary>Maps a premultiplied buffer's pixels to a palette, in place.</summary>
    /// <param name="pixels">The pixels.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="palette">The palette.</param>
    /// <param name="dither">How the error is spread.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <exception cref="ArgumentOutOfRangeException">The layout does not fit the buffer, or the dither is unknown.</exception>
    public static void Remap(Span<byte> pixels, ImageBufferLayout layout, ImagePalette palette, ImageDither dither, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(palette);
        FrameLayout.Validate(layout, pixels.Length, nameof(pixels));
        if ((uint)dither > (uint)ImageDither.Ordered)
        {
            throw new ArgumentOutOfRangeException(nameof(dither), dither, "The dither is not known.");
        }

        using var search = new PaletteSearch(palette);
        if (dither == ImageDither.FloydSteinberg)
        {
            Diffuse(pixels, layout, search, palette.HasClear, cancellationToken);
            return;
        }

        var spread = dither == ImageDither.Ordered ? FullRange / (float)Math.Pow(palette.Colors.Length, Third) : 0;
        var settings = new RemapSettings(palette.HasClear, spread);
        var rowBytes = layout.Size.Width * FramePixel.Bytes;
        for (var row = 0; row < layout.Size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RemapRows.Plain(FrameLayout.Row(pixels, layout, row)[..rowBytes], row, search, settings);
        }
    }

    /// <summary>Chooses a palette for a frame and maps the frame to it, in place.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="colors">The most entries, counting a clear entry if needed.</param>
    /// <param name="dither">How the error is spread.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>The palette the frame now uses.</returns>
    public static ImagePalette Reduce(ImageFrame frame, int colors, ImageDither dither, CancellationToken cancellationToken)
    {
        var palette = CreatePalette(frame, colors, cancellationToken);
        Remap(frame, palette, dither, cancellationToken);
        return palette;
    }

    /// <summary>
    /// Maps every row with Floyd-Steinberg error diffusion, in bands of rows that alternate direction. Each pixel waits on the error of
    /// the pixel before it, so one row is one long chain of dependent work; the rows of a band run together, each two pixels behind
    /// the row above, which is as soon as the row above has passed on everything the pixel needs.
    /// </summary>
    /// <param name="pixels">The pixels.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="search">The palette search.</param>
    /// <param name="hasClear">Whether faint pixels become clear.</param>
    /// <param name="cancellationToken">Cancels between bands.</param>
    private static void Diffuse(Span<byte> pixels, ImageBufferLayout layout, in PaletteSearch search, bool hasClear, CancellationToken cancellationToken)
    {
        // Every error row starts clear, and each pixel clears its entry as it reads it, so no row is cleared again.
        var length = layout.Size.Width + ErrorMargin;
        var rented = ArrayPool<Vector128<int>>.Shared.Rent(length * DiffusionBands.Slots);
        try
        {
            var errors = rented.AsSpan(0, length * DiffusionBands.Slots);
            errors.Clear();
            var first = 0;
            for (var top = 0; top < layout.Size.Height; top += DiffusionBands.Rows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var band = new DiffusionBand(top, Math.Min(DiffusionBands.Rows, layout.Size.Height - top), (top / DiffusionBands.Rows & 1) == 0, first);
                DiffusionBands.Map(pixels, layout, band, errors, search, hasClear);
                first = (first + band.Count) % DiffusionBands.Slots;
            }
        }
        finally
        {
            ArrayPool<Vector128<int>>.Shared.Return(rented);
        }
    }
}
