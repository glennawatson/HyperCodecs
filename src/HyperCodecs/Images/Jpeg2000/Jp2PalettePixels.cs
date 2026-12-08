// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Renders direct and palette-mapped JP2 channels from reconstructed components (T.800 I.5.3.4–6).</summary>
internal static class Jp2PalettePixels
{
    /// <summary>The offset of the opacity byte in an RGBA pixel.</summary>
    private const int AlphaShift = Jpeg2000SamplePrecision.ByteBits * Jpeg2000Header.ColorComponents;

    /// <summary>The packed alpha byte of an opaque pixel.</summary>
    private const uint Opaque = (uint)byte.MaxValue << AlphaShift;

    /// <summary>Packs a tile with palette mapping and no intermediate index image.</summary>
    /// <typeparam name="T">The integer or floating-point coefficient type.</typeparam>
    /// <param name="planes">All reconstructed component planes.</param>
    /// <param name="size">The tile dimensions.</param>
    /// <param name="transform">Whether to invert the codestream colour transform.</param>
    /// <param name="palette">The compiled palette and routes.</param>
    /// <param name="destination">The output starting at the tile's first pixel.</param>
    /// <param name="stride">The distance between output rows in pixels.</param>
    /// <param name="token">Cancels writing the tile.</param>
    internal static void Pack<T>(ReadOnlySpan<T> planes, ImageSize size, bool transform, scoped in Jp2Palette palette, Span<byte> destination, int stride, CancellationToken token)
        where T : unmanaged
    {
        var area = size.Width * size.Height;
        var pixels = MemoryMarshal.Cast<byte, uint>(destination);
        if (transform)
        {
            Jpeg2000Pixels.PackTile(planes[..(area * Jpeg2000Header.ColorComponents)], size, true, destination, stride, token);
            if (palette.AlphaComponent >= 0)
            {
                ApplyTransformedOpacity(planes.Slice(palette.AlphaComponent * area, area), size, palette, pixels, stride, token);
            }

            return;
        }

        if (CanGather<T>(palette))
        {
            PackIndexed(MemoryMarshal.Cast<T, int>(planes), size, palette, pixels, stride, token);
            return;
        }

        PackChannels(planes, size, palette, pixels, stride, token);
    }

    /// <summary>Fills an empty tile with the palette colour associated with its zero coefficients.</summary>
    /// <param name="size">The tile dimensions.</param>
    /// <param name="palette">The compiled palette and routes.</param>
    /// <param name="destination">The output starting at the tile's first pixel.</param>
    /// <param name="stride">The distance between rows in pixels.</param>
    /// <param name="token">Cancels writing the tile.</param>
    internal static void FillEmpty(ImageSize size, scoped in Jp2Palette palette, Span<byte> destination, int stride, CancellationToken token)
    {
        var pixel = palette.AlphaComponent < 0 ? Opaque : 0;
        for (var component = 0; component < palette.Routes.Length; component++)
        {
            pixel |= Contribution(0, palette.Routes[component], palette.Table(component));
        }

        var native = FinalizePixel(pixel, palette.Premultiplied);
        var pixels = MemoryMarshal.Cast<byte, uint>(destination);
        for (var y = 0; y < size.Height; y++)
        {
            token.ThrowIfCancellationRequested();
            pixels.Slice(y * stride, size.Width).Fill(native);
        }
    }

    /// <summary>Tests whether a single-index reversible tile can use eight packed lookups per vector.</summary>
    /// <typeparam name="T">The reconstructed sample type.</typeparam>
    /// <param name="palette">The compiled palette.</param>
    /// <returns>Whether this is a direct gather of packed pixels without a final colour projection.</returns>
    private static bool CanGather<T>(scoped in Jp2Palette palette)
        where T : unmanaged => typeof(T) == typeof(int) && BitConverter.IsLittleEndian && Avx2.IsSupported
            && palette.Routes.Length == 1 && palette.Routes[0].Direct == 0 && !palette.Premultiplied;

    /// <summary>Gathers already packed pixels from a single index component.</summary>
    /// <param name="indices">The reversible index component.</param>
    /// <param name="size">The tile dimensions.</param>
    /// <param name="palette">The compiled palette.</param>
    /// <param name="pixels">The destination starting at the tile's first pixel.</param>
    /// <param name="stride">The number of pixels between output rows.</param>
    /// <param name="token">Cancels writing the tile.</param>
    private static void PackIndexed(ReadOnlySpan<int> indices, ImageSize size, scoped in Jp2Palette palette, Span<uint> pixels, int stride, CancellationToken token)
    {
        var lookup = palette.Table(0);
        var precision = palette.Routes[0].Precision;
        var bias = precision.Signed ? 0 : precision.Midpoint;
        var maximum = Math.Min(precision.Signed ? precision.Midpoint - 1 : precision.Maximum, lookup.Length - 1);
        var opaque = palette.AlphaComponent < 0 ? Opaque : 0;
        for (var y = 0; y < size.Height; y++)
        {
            token.ThrowIfCancellationRequested();
            GatherRow(indices.Slice(y * size.Width, size.Width), pixels.Slice(y * stride, size.Width), lookup, new(bias, maximum, opaque));
        }
    }

    /// <summary>Clamps the normalized indices before gathering within the bounded table.</summary>
    /// <param name="indices">The signed index component row.</param>
    /// <param name="pixels">The matching output row.</param>
    /// <param name="table">The packed palette entries.</param>
    /// <param name="range">The level shift, last reachable entry and opaque bit.</param>
    private static unsafe void GatherRow(ReadOnlySpan<int> indices, Span<uint> pixels, ReadOnlySpan<uint> table, GatherRange range)
    {
        var bias = Vector256.Create(range.Bias);
        var maximum = Vector256.Create(range.Maximum);
        var opaque = Vector256.Create(range.Opaque);
        var x = 0;
        fixed (uint* lookup = table)
        {
            for (; x <= indices.Length - Vector256<int>.Count; x += Vector256<int>.Count)
            {
                var source = Vector256.LoadUnsafe(in indices[x]);
                var clamped = Vector256.Clamp(source + bias, Vector256<int>.Zero, maximum);
                var colors = Avx2.GatherVector256(lookup, clamped, sizeof(uint));
                (colors | opaque).StoreUnsafe(ref pixels[x]);
            }
        }

        for (; x < indices.Length; x++)
        {
            pixels[x] = table[Math.Clamp(indices[x] + range.Bias, 0, range.Maximum)] | range.Opaque;
        }
    }

    /// <summary>Composes all direct and indexed contributions, covering mixed source layouts.</summary>
    /// <typeparam name="T">The reconstructed sample type.</typeparam>
    /// <param name="planes">The reconstructed component planes.</param>
    /// <param name="size">The tile dimensions.</param>
    /// <param name="palette">The compiled palette.</param>
    /// <param name="pixels">The destination starting at the tile's first pixel.</param>
    /// <param name="stride">The distance between output rows in pixels.</param>
    /// <param name="token">Cancels writing the tile.</param>
    private static void PackChannels<T>(ReadOnlySpan<T> planes, ImageSize size, scoped in Jp2Palette palette, Span<uint> pixels, int stride, CancellationToken token)
        where T : unmanaged
    {
        var area = size.Width * size.Height;
        var background = palette.AlphaComponent < 0 ? Opaque : 0;
        for (var y = 0; y < size.Height; y++)
        {
            token.ThrowIfCancellationRequested();
            var row = pixels.Slice(y * stride, size.Width);
            row.Fill(background);
            for (var component = 0; component < palette.Routes.Length; component++)
            {
                AddRow(planes.Slice((component * area) + (y * size.Width), size.Width), row, palette.Routes[component], palette.Table(component));
            }

            FinishRow(row, palette.Premultiplied);
        }
    }

    /// <summary>Adds the projected colour and opacity bits from one planar row.</summary>
    /// <typeparam name="T">The reconstructed sample type.</typeparam>
    /// <param name="source">The samples in this row.</param>
    /// <param name="row">The output row in little-endian packed order.</param>
    /// <param name="route">The source component's mapping.</param>
    /// <param name="table">The source component's table.</param>
    private static void AddRow<T>(ReadOnlySpan<T> source, Span<uint> row, Jp2PaletteRoute route, ReadOnlySpan<uint> table)
        where T : unmanaged
    {
        if (route.Direct == 0 && !route.Indexed)
        {
            return;
        }

        var scale = route.Precision.LossyScale;
        for (var x = 0; x < row.Length; x++)
        {
            row[x] |= Contribution(ReadCentered(source, x, scale), route, table);
        }
    }

    /// <summary>Applies optional alpha after the inverse RGB transform, not to its coded luma or differences.</summary>
    /// <typeparam name="T">The reconstructed sample type.</typeparam>
    /// <param name="source">The opacity index plane when outside the transformed RGB components.</param>
    /// <param name="size">The tile dimensions.</param>
    /// <param name="palette">The component mapping.</param>
    /// <param name="pixels">The transformed colour pixels.</param>
    /// <param name="stride">The distance between output rows in pixels.</param>
    /// <param name="token">Cancels applying opacity.</param>
    private static void ApplyTransformedOpacity<T>(ReadOnlySpan<T> source, ImageSize size, scoped in Jp2Palette palette, Span<uint> pixels, int stride, CancellationToken token)
        where T : unmanaged
    {
        var component = palette.AlphaComponent;
        var route = palette.Routes[component];
        var table = palette.Table(component);
        var midpoint = route.Precision.Midpoint;
        var scale = route.Precision.LossyScale;
        for (var y = 0; y < size.Height; y++)
        {
            token.ThrowIfCancellationRequested();
            var row = pixels.Slice(y * stride, size.Width);
            for (var x = 0; x < row.Length; x++)
            {
                var centered = component < Jpeg2000Header.ColorComponents
                    ? (byte)(Jpeg2000Pixels.Native(row[x]) >> (component * Jpeg2000SamplePrecision.ByteBits)) - midpoint
                    : ReadCentered(source, (y * size.Width) + x, scale);
                var alpha = Contribution(centered, route, table) >> AlphaShift;
                row[x] = Jpeg2000Opacity.Apply(row[x], alpha, palette.Premultiplied);
            }
        }
    }

    /// <summary>Reads a true centered sample from either inverse wavelet representation.</summary>
    /// <typeparam name="T">The reconstructed sample type.</typeparam>
    /// <param name="source">The planar samples.</param>
    /// <param name="offset">The position of this sample.</param>
    /// <param name="scale">The scale undoing the normalized float quantizer representation.</param>
    /// <returns>The centered component value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ReadCentered<T>(ReadOnlySpan<T> source, int offset, float scale)
        where T : unmanaged => typeof(T) == typeof(int)
            ? MemoryMarshal.Cast<T, int>(source)[offset]
            : (int)MathF.Round(MemoryMarshal.Cast<T, float>(source)[offset] * scale);

    /// <summary>Projects a sample to its output bytes, clipping indexes at the ends of the palette.</summary>
    /// <param name="centered">The inverse wavelet output in component units.</param>
    /// <param name="route">The direct and indexed channel associations.</param>
    /// <param name="table">The packed palette lookup.</param>
    /// <returns>The component's packed contribution.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint Contribution(int centered, Jp2PaletteRoute route, ReadOnlySpan<uint> table)
    {
        var maximum = route.Precision.Maximum;
        var sample = Math.Clamp(centered + route.Precision.Midpoint, 0, maximum);
        var result = route.Direct == 0 ? 0 : ((uint)((sample * byte.MaxValue) + (maximum >> 1)) / (uint)maximum) * route.Direct;
        if (route.Indexed)
        {
            var index = route.Precision.Signed ? Math.Clamp(centered, 0, route.Precision.Midpoint - 1) : sample;
            result |= table[Math.Min(index, table.Length - 1)];
        }

        return result;
    }

    /// <summary>Converts byte order or recovers straight colours only when necessary.</summary>
    /// <param name="row">The composed little-endian RGBA values.</param>
    /// <param name="premultiplied">Whether to undo premultiplication.</param>
    private static void FinishRow(Span<uint> row, bool premultiplied)
    {
        if (!premultiplied && BitConverter.IsLittleEndian)
        {
            return;
        }

        for (var x = 0; x < row.Length; x++)
        {
            row[x] = FinalizePixel(row[x], premultiplied);
        }
    }

    /// <summary>Converts one composed pixel to native byte order and straight alpha.</summary>
    /// <param name="pixel">The composed little-endian value.</param>
    /// <param name="premultiplied">Whether to undo premultiplication.</param>
    /// <returns>The native RGBA8 pixel with straight alpha.</returns>
    private static uint FinalizePixel(uint pixel, bool premultiplied) => premultiplied
        ? Jpeg2000Opacity.Apply(Jpeg2000Pixels.Native(pixel), pixel >> AlphaShift, true)
        : Jpeg2000Pixels.Native(pixel);

    /// <summary>The invariant values for a row of gathered pixels.</summary>
    /// <param name="Bias">The index level shift (zero for a signed component).</param>
    /// <param name="Maximum">The last palette entry reachable at the source precision.</param>
    /// <param name="Opaque">The bits used when the image has no alpha.</param>
    private readonly record struct GatherRange(int Bias, int Maximum, uint Opaque);
}
