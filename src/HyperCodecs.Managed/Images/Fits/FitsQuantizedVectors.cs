// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace HyperCodecs.Images.Fits;

/// <summary>Restores signed FITS integer grids in double precision before narrowing the output.</summary>
internal static class FitsQuantizedVectors
{
    /// <summary>The dither correction applied after subtracting the random value.</summary>
    internal const double HalfStep = 0.5;

    /// <summary>Restores full vectors and leaves the remaining scalar samples to the caller.</summary>
    /// <typeparam name="T">The original floating-point type.</typeparam>
    /// <param name="source">The quantized integer words.</param>
    /// <param name="target">The uncompressed destination, which may overlap the integers.</param>
    /// <param name="noise">The prescribed dither values, or empty for undithered grids.</param>
    /// <param name="grid">The scale, zero point, and reserved sample codes.</param>
    /// <returns>The number of samples restored.</returns>
    internal static int Restore<T>(ReadOnlySpan<int> source, Span<T> target, ReadOnlySpan<float> noise, in FitsQuantizedVectorsGrid grid)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (!Vector128.IsHardwareAccelerated)
        {
            return 0;
        }

        var count = source.Length - (source.Length % Vector128<int>.Count);
        if (Avx.IsSupported)
        {
            RestoreAvx(source[..count], target, noise, grid);
        }
        else
        {
            RestorePortable(source[..count], target, noise, grid);
        }

        return count;
    }

    /// <summary>Uses AVX to convert four signed samples directly to double precision.</summary>
    /// <typeparam name="T">The original floating-point type.</typeparam>
    /// <param name="source">A whole number of four-word vectors.</param>
    /// <param name="target">The uncompressed destination.</param>
    /// <param name="noise">The optional dither run.</param>
    /// <param name="grid">The quantization parameters.</param>
    internal static void RestoreAvx<T>(ReadOnlySpan<int> source, Span<T> target, ReadOnlySpan<float> noise, in FitsQuantizedVectorsGrid grid)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        ref var input = ref MemoryMarshal.GetReference(source);
        ref var random = ref MemoryMarshal.GetReference(noise);
        ref var output = ref MemoryMarshal.GetReference(target);
        var scale = Vector256.Create(grid.Scale);
        var zero = Vector256.Create(grid.Zero);
        var nan = Vector256.Create(double.NaN);
        for (nuint index = 0; index < (nuint)source.Length; index += (nuint)Vector128<int>.Count)
        {
            var words = Vector128.LoadUnsafe(ref input, index);
            var values = Avx.ConvertToVector256Double(words);
            if (!noise.IsEmpty)
            {
                values = (values - Avx.ConvertToVector256Double(Vector128.LoadUnsafe(ref random, index))) + Vector256.Create(HalfStep);
            }

            var result = (values * scale) + zero;
            if (grid.ZeroMarker is { } zeroMarker)
            {
                result = Vector256.AndNot(result, ExtendMask(Vector128.Equals(words, Vector128.Create(zeroMarker))));
            }

            if (grid.Blank is { } blank)
            {
                result = Vector256.ConditionalSelect(ExtendMask(Vector128.Equals(words, Vector128.Create(blank))), nan, result);
            }

            if (typeof(T) == typeof(float))
            {
                Avx.ConvertToVector128Single(result).As<float, T>().StoreUnsafe(ref output, index);
            }
            else
            {
                result.As<double, T>().StoreUnsafe(ref output, index);
            }
        }
    }

    /// <summary>Widens pairs of signed words on platforms without AVX.</summary>
    /// <typeparam name="T">The original floating-point type.</typeparam>
    /// <param name="source">A whole number of four-word vectors.</param>
    /// <param name="target">The uncompressed destination.</param>
    /// <param name="noise">The optional dither run.</param>
    /// <param name="grid">The quantization parameters.</param>
    internal static void RestorePortable<T>(ReadOnlySpan<int> source, Span<T> target, ReadOnlySpan<float> noise, in FitsQuantizedVectorsGrid grid)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        ref var input = ref MemoryMarshal.GetReference(source);
        ref var random = ref MemoryMarshal.GetReference(noise);
        ref var output = ref MemoryMarshal.GetReference(target);
        var dithered = !noise.IsEmpty;
        for (nuint index = 0; index < (nuint)source.Length; index += (nuint)Vector128<int>.Count)
        {
            var words = Vector128.LoadUnsafe(ref input, index);
            var randomValues = dithered ? Vector128.LoadUnsafe(ref random, index) : Vector128<float>.Zero;
            var lower = RestorePair(Vector128.WidenLower(words), Vector128.WidenLower(randomValues), dithered, grid);
            var upper = RestorePair(Vector128.WidenUpper(words), Vector128.WidenUpper(randomValues), dithered, grid);
            if (typeof(T) == typeof(float))
            {
                Vector128.Narrow(lower, upper).As<float, T>().StoreUnsafe(ref output, index);
            }
            else
            {
                lower.As<double, T>().StoreUnsafe(ref output, index);
                upper.As<double, T>().StoreUnsafe(ref output, index + (nuint)Vector128<double>.Count);
            }
        }
    }

    /// <summary>Extends each 32-bit sign mask into a full double lane.</summary>
    /// <param name="mask">The 32-bit mask words.</param>
    /// <returns>The extended four-lane mask.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<double> ExtendMask(Vector128<int> mask) =>
        Vector256.Create(Vector128.WidenLower(mask), Vector128.WidenUpper(mask)).AsDouble();

    /// <summary>Reconstructs two portable double lanes and applies the reserved sample codes.</summary>
    /// <param name="words">The widened signed integers.</param>
    /// <param name="noise">The widened random values.</param>
    /// <param name="dithered">Whether to subtract the random values.</param>
    /// <param name="grid">The quantization parameters.</param>
    /// <returns>The two reconstructed floating-point values.</returns>
    private static Vector128<double> RestorePair(Vector128<long> words, Vector128<double> noise, bool dithered, in FitsQuantizedVectorsGrid grid)
    {
        var values = Vector128.ConvertToDouble(words);
        var adjusted = dithered ? (values - noise) + Vector128.Create(HalfStep) : values;
        var restored = (adjusted * grid.Scale) + Vector128.Create(grid.Zero);
        if (grid.ZeroMarker is { } zeroMarker)
        {
            restored = Vector128.AndNot(restored, Vector128.Equals(words, Vector128.Create((long)zeroMarker)).AsDouble());
        }

        return grid.Blank is { } blank
            ? Vector128.ConditionalSelect(Vector128.Equals(words, Vector128.Create((long)blank)).AsDouble(), Vector128.Create(double.NaN), restored)
            : restored;
    }
}
