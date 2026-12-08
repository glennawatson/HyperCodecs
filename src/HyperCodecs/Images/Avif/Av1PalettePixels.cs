// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace HyperCodecs.Images.Avif;

/// <summary>Expands palette indices to packed RGBA pixels.</summary>
internal static class Av1PalettePixels
{
    /// <summary>The number of luma samples expanded by one byte shuffle.</summary>
    private const int LumaLanes = 16;

    /// <summary>Writes a packed RGBA row with a scalar tail and fallback.</summary>
    /// <param name="indices">The row's validated indices.</param>
    /// <param name="colors">The two or eight native-endian packed colors.</param>
    /// <param name="pixels">The output row, one word per index.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Write(ReadOnlySpan<byte> indices, ReadOnlySpan<uint> colors, Span<uint> pixels) =>
        Write(indices, colors, pixels, Vector128.IsHardwareAccelerated, Avx2.IsSupported);

    /// <summary>Writes a packed RGBA row, choosing which vector paths may run.</summary>
    /// <param name="indices">The row's validated indices.</param>
    /// <param name="colors">The two or eight native-endian packed colors.</param>
    /// <param name="pixels">The output row, one word per index.</param>
    /// <param name="vector128">Whether two-color rows may use 128-bit vectors.</param>
    /// <param name="avx2">Whether eight-color rows may use AVX2 permutes.</param>
    internal static void Write(ReadOnlySpan<byte> indices, ReadOnlySpan<uint> colors, Span<uint> pixels, bool vector128, bool avx2)
    {
        var column = 0;
        if (colors.Length == Av1Palette.MinimumColors)
        {
            column = vector128 ? WriteBinaryVectors(indices, colors, pixels) : 0;
        }
        else if (avx2)
        {
            column = WritePaletteVectors(indices, colors, pixels);
        }

        for (; column < indices.Length; column++)
        {
            pixels[column] = colors[indices[column]];
        }
    }

    /// <summary>Expands palette indices directly into a native luma raster.</summary>
    /// <param name="map">The decoded index map.</param>
    /// <param name="stride">The index-map stride.</param>
    /// <param name="target">The visible tile and output stride.</param>
    /// <param name="palette">The coded luma values.</param>
    /// <param name="destination">The luma plane.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void WriteLuma(ReadOnlySpan<byte> map, int stride, Av1RasterTarget target, ReadOnlySpan<byte> palette, Span<byte> destination, CancellationToken cancellationToken) =>
        WriteLuma(map, stride, target, palette, destination, Vector128.IsHardwareAccelerated, cancellationToken);

    /// <summary>Expands palette indices into a luma raster, choosing whether vectors may run.</summary>
    /// <param name="map">The decoded index map.</param>
    /// <param name="stride">The index-map stride.</param>
    /// <param name="target">The visible tile and output stride.</param>
    /// <param name="palette">The coded luma values.</param>
    /// <param name="destination">The luma plane.</param>
    /// <param name="vector128">Whether wide enough rows may use byte shuffles.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void WriteLuma(ReadOnlySpan<byte> map, int stride, Av1RasterTarget target, ReadOnlySpan<byte> palette, Span<byte> destination, bool vector128, CancellationToken cancellationToken)
    {
        var width = target.Visible.Width;
        var vectorize = width >= LumaLanes && vector128;
        var lookup = vectorize ? CreateLumaLookup(palette) : default;
        for (var row = 0; row < target.Visible.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var indices = map.Slice(row * stride, width);
            var pixels = destination.Slice(row * target.Stride, width);
            var column = vectorize ? WriteLumaVectors(indices, lookup, pixels) : 0;
            for (; column < width; column++)
            {
                pixels[column] = palette[indices[column]];
            }
        }
    }

    /// <summary>Loads the palette once into the vector lookup table.</summary>
    /// <param name="palette">The coded luma values.</param>
    /// <returns>The table used by each visible row.</returns>
    private static Vector128<byte> CreateLumaLookup(ReadOnlySpan<byte> palette)
    {
        Span<byte> entries = stackalloc byte[LumaLanes];
        entries.Clear();
        palette.CopyTo(entries);
        return Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(entries));
    }

    /// <summary>Uses a byte permutation to look up sixteen palette entries at once.</summary>
    /// <param name="indices">The row's indices.</param>
    /// <param name="lookup">The palette packed into a shuffle table.</param>
    /// <param name="pixels">The visible luma row.</param>
    /// <returns>The number of samples written by permutations.</returns>
    private static int WriteLumaVectors(ReadOnlySpan<byte> indices, Vector128<byte> lookup, Span<byte> pixels)
    {
        ref var input = ref MemoryMarshal.GetReference(indices);
        ref var output = ref MemoryMarshal.GetReference(pixels);
        var column = 0;
        for (; column <= indices.Length - LumaLanes; column += LumaLanes)
        {
            var symbols = Vector128.LoadUnsafe(ref input, (nuint)column);
            Vector128.Shuffle(lookup, symbols).StoreUnsafe(ref output, (nuint)column);
        }

        return column;
    }

    /// <summary>Writes all complete four-pixel groups with 128-bit vectors.</summary>
    /// <param name="indices">The row's indices, each zero or one.</param>
    /// <param name="colors">The two native-endian packed colours.</param>
    /// <param name="pixels">The output row, one word per index.</param>
    /// <returns>The number of indices converted.</returns>
    private static int WriteBinaryVectors(ReadOnlySpan<byte> indices, ReadOnlySpan<uint> colors, Span<uint> pixels)
    {
        ref var input = ref MemoryMarshal.GetReference(indices);
        ref var output = ref MemoryMarshal.GetReference(pixels);
        var low = Vector128.Create(colors[0]);
        var high = Vector128.Create(colors[1]);
        var step = Vector128<uint>.Count;
        var column = 0;
        for (; column <= indices.Length - step; column += step)
        {
            var bytes = Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref input, column))).AsByte();
            var selection = Vector128.WidenLower(Vector128.WidenLower(bytes));
            var zero = Vector128.Equals(selection, Vector128<uint>.Zero);
            Vector128.ConditionalSelect(zero, low, high).StoreUnsafe(ref output, (nuint)column);
        }

        return column;
    }

    /// <summary>Looks up eight validated indices at a time using an AVX2 permutation.</summary>
    /// <param name="indices">The row's validated indices.</param>
    /// <param name="colors">The eight-slot native-endian packed palette.</param>
    /// <param name="pixels">The output row, one word per index.</param>
    /// <returns>The number of indices converted.</returns>
    private static int WritePaletteVectors(ReadOnlySpan<byte> indices, ReadOnlySpan<uint> colors, Span<uint> pixels)
    {
        var palette = Vector256.Create(colors).AsInt32();
        ref var input = ref MemoryMarshal.GetReference(indices);
        ref var output = ref MemoryMarshal.GetReference(pixels);
        var step = Vector256<uint>.Count;
        var column = 0;
        for (; column <= indices.Length - step; column += step)
        {
            var bytes = Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref input, column))).AsByte();
            var wide = Vector256.WidenLower(Vector128.WidenLower(bytes).ToVector256Unsafe());
            Avx2.PermuteVar8x32(palette, wide.AsInt32()).AsUInt32().StoreUnsafe(ref output, (nuint)column);
        }

        return column;
    }
}
