// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Applies inverse level shift and the optional Annex G component transform.</summary>
internal static class Jpeg2000Pixels
{
    /// <summary>The shift from signed coefficients to unsigned eight-bit samples.</summary>
    private const int Midpoint = 128;

    /// <summary>The denominator shift of the reversible component transform.</summary>
    private const int TransformShift = 2;

    /// <summary>The bit offset of green in a little-endian packed pixel.</summary>
    private const int GreenOffset = 8;

    /// <summary>The bit offset of blue in a little-endian packed pixel.</summary>
    private const int BlueOffset = 16;

    /// <summary>The multiplier that repeats an eight-bit sample into three channels.</summary>
    private const uint ReplicateGray = 0x00010101;

    /// <summary>The alpha bits of an opaque little-endian packed pixel.</summary>
    private const uint Opaque = 0xFF000000;

    /// <summary>The Cr coefficient for red in T.800 equation G-12.</summary>
    private const float RedChromaRed = 1.402F;

    /// <summary>The Cb coefficient subtracted from green in T.800 equation G-13.</summary>
    private const float GreenChromaBlue = 0.34413F;

    /// <summary>The Cr coefficient subtracted from green in T.800 equation G-13.</summary>
    private const float GreenChromaRed = 0.71414F;

    /// <summary>The Cb coefficient for blue in T.800 equation G-14.</summary>
    private const float BlueChromaBlue = 1.772F;

    /// <summary>Writes the inverse level shift for a tile with no coded coefficients (T.800 G.1.2).</summary>
    /// <param name="size">The tile dimensions.</param>
    /// <param name="channels">The optional opacity association.</param>
    /// <param name="destination">The output starting at the tile's first pixel.</param>
    /// <param name="stride">The distance between output rows, in pixels.</param>
    /// <param name="token">Cancels writing pixels.</param>
    internal static void FillEmptyTile(ImageSize size, Jp2Channels channels, Span<byte> destination, int stride, CancellationToken token)
    {
        var pixels = MemoryMarshal.Cast<byte, uint>(destination);
        var midpoint = Native((Midpoint * ReplicateGray) | Opaque);
        if (channels.Opacity != 0)
        {
            midpoint = Jpeg2000Opacity.Apply(midpoint, Midpoint, channels.Premultiplied);
        }

        for (var row = 0; row < size.Height; row++)
        {
            token.ThrowIfCancellationRequested();
            pixels.Slice(row * stride, size.Width).Fill(midpoint);
        }
    }

    /// <summary>Packs a tile with explicit colour associations or optional opacity (T.800 I.5.3.6).</summary>
    /// <typeparam name="T">The reconstructed integer or floating-point sample type.</typeparam>
    /// <param name="planes">The complete tile's component planes.</param>
    /// <param name="size">The tile dimensions.</param>
    /// <param name="transform">Whether to invert the RGB component transform.</param>
    /// <param name="channels">The JP2 colour and opacity associations.</param>
    /// <param name="destination">The packed output at the first pixel of this tile.</param>
    /// <param name="stride">The distance between packed rows in pixels.</param>
    /// <param name="token">Cancels packed output.</param>
    internal static void PackTile<T>(ReadOnlySpan<T> planes, ImageSize size, bool transform, Jp2Channels channels, Span<byte> destination, int stride, CancellationToken token)
        where T : unmanaged
    {
        if (channels.IsDefault)
        {
            PackTile(planes, size, transform, destination, stride, token);
            return;
        }

        var area = size.Width * size.Height;
        var red = planes.Slice(channels.Red * area, area);
        var green = planes.Slice(channels.Green * area, area);
        var blue = planes.Slice(channels.Blue * area, area);
        var alpha = channels.Opacity == 0 ? [] : planes.Slice((channels.Opacity - 1) * area, area);
        var pixels = MemoryMarshal.Cast<byte, uint>(destination);
        for (var row = 0; row < size.Height; row++)
        {
            token.ThrowIfCancellationRequested();
            var start = row * size.Width;
            var target = pixels.Slice(row * stride, size.Width);
            if (channels.IsGray)
            {
                PackGrayscale(red.Slice(start, size.Width), target);
            }
            else
            {
                PackRedGreenBlue(red.Slice(start, size.Width), green.Slice(start, size.Width), blue.Slice(start, size.Width), transform, target);
            }

            if (!alpha.IsEmpty)
            {
                Jpeg2000Opacity.MergeRow(alpha.Slice(start, size.Width), target, channels.Premultiplied);
            }
        }
    }

    /// <summary>Packs one tile directly into its image rows without a second pixel buffer.</summary>
    /// <typeparam name="T">Either integer 5/3 coefficients or floating-point 9/7 coefficients.</typeparam>
    /// <param name="planes">The reconstructed component planes.</param>
    /// <param name="size">The tile dimensions.</param>
    /// <param name="transform">Whether to undo the component transform before converting to bytes.</param>
    /// <param name="destination">The output starting at the first pixel of the tile.</param>
    /// <param name="stride">The distance between output rows, in pixels.</param>
    /// <param name="token">Cancels packed output.</param>
    internal static void PackTile<T>(ReadOnlySpan<T> planes, ImageSize size, bool transform, Span<byte> destination, int stride, CancellationToken token)
        where T : unmanaged
    {
        var area = size.Width * size.Height;
        var pixels = MemoryMarshal.Cast<byte, uint>(destination);
        if (stride == size.Width)
        {
            token.ThrowIfCancellationRequested();
            PackSamples(planes, 0, area, area, transform, pixels);
            return;
        }

        for (var row = 0; row < size.Height; row++)
        {
            token.ThrowIfCancellationRequested();
            PackSamples(planes, row * size.Width, size.Width, area, transform, pixels.Slice(row * stride, size.Width));
        }
    }

    /// <summary>Applies inverse level shift and clamps a vector of samples to eight bits.</summary>
    /// <param name="signed">The signed sample vector.</param>
    /// <returns>The normalized unsigned samples.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<uint> Unsigned(Vector128<int> signed) =>
        Vector128.Clamp(signed + Vector128.Create(Midpoint), Vector128<int>.Zero, Vector128.Create((int)byte.MaxValue)).AsUInt32();

    /// <summary>Applies inverse level shift and clamps a scalar sample to eight bits.</summary>
    /// <param name="signed">The signed sample.</param>
    /// <returns>The normalized unsigned sample.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint Unsigned(int signed) => (uint)Math.Clamp(signed + Midpoint, 0, byte.MaxValue);

    /// <summary>Clips and rounds four irreversible samples before adding the integer level shift.</summary>
    /// <param name="signed">The signed sample vector.</param>
    /// <returns>The unsigned integer channel values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<uint> Unsigned(Vector128<float> signed)
    {
        var clipped = Vector128.Clamp(signed, Vector128.Create((float)-Midpoint), Vector128.Create((float)(byte.MaxValue - Midpoint)));
        return (Vector128.ConvertToInt32(Vector128.Round(clipped)) + Vector128.Create(Midpoint)).AsUInt32();
    }

    /// <summary>Clips and rounds an irreversible sample before adding the integer level shift.</summary>
    /// <param name="signed">The signed sample.</param>
    /// <returns>The unsigned integer channel value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint Unsigned(float signed) => (uint)((int)MathF.Round(Math.Clamp(signed, -Midpoint, byte.MaxValue - Midpoint)) + Midpoint);

    /// <summary>Converts between packed little-endian and native-order pixels.</summary>
    /// <param name="pixel">The packed pixel.</param>
    /// <returns>The pixel written in the opposite representation if the platform is big-endian.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint Native(uint pixel) => Jpeg2000ByteOrder.Native(pixel, BitConverter.IsLittleEndian);

    /// <summary>Inverts the reversible component transform (T.800 G.2.2).</summary>
    /// <param name="first">Luma, replaced with red.</param>
    /// <param name="second">Blue difference, replaced with green.</param>
    /// <param name="third">Red difference, replaced with blue.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Restore(ref int first, ref int second, ref int third)
    {
        var green = first - ((second + third) >> TransformShift);
        first = third + green;
        third = second + green;
        second = green;
    }

    /// <summary>Inverts the reversible component transform for a vector of samples.</summary>
    /// <param name="first">Luma, replaced with red.</param>
    /// <param name="second">Blue difference, replaced with green.</param>
    /// <param name="third">Red difference, replaced with blue.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Restore(ref Vector128<int> first, ref Vector128<int> second, ref Vector128<int> third)
    {
        var green = first - ((second + third) >> TransformShift);
        first = third + green;
        third = second + green;
        second = green;
    }

    /// <summary>Inverts the irreversible component transform (T.800 G.2.1).</summary>
    /// <param name="first">Luma, replaced with red.</param>
    /// <param name="second">Blue difference, replaced with green.</param>
    /// <param name="third">Red difference, replaced with blue.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Restore(ref float first, ref float second, ref float third)
    {
        var luma = first;
        first = luma + (RedChromaRed * third);
        var green = (luma - (GreenChromaBlue * second)) - (GreenChromaRed * third);
        third = luma + (BlueChromaBlue * second);
        second = green;
    }

    /// <summary>Inverts the irreversible component transform for a vector of samples.</summary>
    /// <param name="first">Luma, replaced with red.</param>
    /// <param name="second">Blue difference, replaced with green.</param>
    /// <param name="third">Red difference, replaced with blue.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Restore(ref Vector128<float> first, ref Vector128<float> second, ref Vector128<float> third)
    {
        var luma = first;
        first = luma + (Vector128.Create(RedChromaRed) * third);
        var green = (luma - (Vector128.Create(GreenChromaBlue) * second)) - (Vector128.Create(GreenChromaRed) * third);
        third = luma + (Vector128.Create(BlueChromaBlue) * second);
        second = green;
    }

    /// <summary>Restores one pixel's components using the transform for its sample representation.</summary>
    /// <typeparam name="T">Either a reversible integer or an irreversible float.</typeparam>
    /// <param name="first">Luma, replaced with red.</param>
    /// <param name="second">Blue difference, replaced with green.</param>
    /// <param name="third">Red difference, replaced with blue.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void RestoreSamples<T>(ref T first, ref T second, ref T third)
        where T : unmanaged
    {
        // The packing and plane callers specialize this loop for int or float before passing samples.
        if (typeof(T) == typeof(int))
        {
            Restore(ref Unsafe.As<T, int>(ref first), ref Unsafe.As<T, int>(ref second), ref Unsafe.As<T, int>(ref third));
        }
        else
        {
            Restore(ref Unsafe.As<T, float>(ref first), ref Unsafe.As<T, float>(ref second), ref Unsafe.As<T, float>(ref third));
        }
    }

    /// <summary>Restores several pixels with the transform for their sample representation.</summary>
    /// <typeparam name="T">Either a reversible integer or an irreversible float.</typeparam>
    /// <param name="first">Luma, replaced with red.</param>
    /// <param name="second">Blue difference, replaced with green.</param>
    /// <param name="third">Red difference, replaced with blue.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void RestoreSamples<T>(ref Vector128<T> first, ref Vector128<T> second, ref Vector128<T> third)
        where T : unmanaged
    {
        if (typeof(T) == typeof(int))
        {
            Restore(ref Unsafe.As<Vector128<T>, Vector128<int>>(ref first), ref Unsafe.As<Vector128<T>, Vector128<int>>(ref second), ref Unsafe.As<Vector128<T>, Vector128<int>>(ref third));
        }
        else
        {
            Restore(ref Unsafe.As<Vector128<T>, Vector128<float>>(ref first), ref Unsafe.As<Vector128<T>, Vector128<float>>(ref second), ref Unsafe.As<Vector128<T>, Vector128<float>>(ref third));
        }
    }

    /// <summary>Selects the integer or floating-point SIMD conversion for a contiguous run of pixels.</summary>
    /// <typeparam name="T">Either integer 5/3 coefficients or floating-point 9/7 coefficients.</typeparam>
    /// <param name="planes">The reconstructed tile planes.</param>
    /// <param name="start">The first packed sample in each plane.</param>
    /// <param name="count">The number of output pixels.</param>
    /// <param name="area">The number of samples in a complete plane.</param>
    /// <param name="transform">Whether to invert the component transform.</param>
    /// <param name="pixels">The packed output.</param>
    private static void PackSamples<T>(ReadOnlySpan<T> planes, int start, int count, int area, bool transform, Span<uint> pixels)
        where T : unmanaged
    {
        var first = planes.Slice(start, count);
        if (planes.Length == area)
        {
            PackGrayscale(first, pixels);
            return;
        }

        var second = planes.Slice(start + area, count);
        var third = planes.Slice(start + area + area, count);
        PackRedGreenBlue(first, second, third, transform, pixels);
    }

    /// <summary>Packs the grayscale component using its reversible or irreversible representation.</summary>
    /// <typeparam name="T">The reconstructed sample type.</typeparam>
    /// <param name="samples">The selected grayscale samples.</param>
    /// <param name="pixels">The packed output.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void PackGrayscale<T>(ReadOnlySpan<T> samples, Span<uint> pixels)
        where T : unmanaged
    {
        if (typeof(T) == typeof(int))
        {
            PackGray(MemoryMarshal.Cast<T, int>(samples), pixels);
        }
        else
        {
            PackGray(MemoryMarshal.Cast<T, float>(samples), pixels);
        }
    }

    /// <summary>Packs RGB or transformed components using their reconstructed representation.</summary>
    /// <typeparam name="T">The reconstructed sample type.</typeparam>
    /// <param name="first">The red or luminance component.</param>
    /// <param name="second">The green or blue-difference component.</param>
    /// <param name="third">The blue or red-difference component.</param>
    /// <param name="transform">Whether to undo the colour transform.</param>
    /// <param name="pixels">The packed output.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void PackRedGreenBlue<T>(ReadOnlySpan<T> first, ReadOnlySpan<T> second, ReadOnlySpan<T> third, bool transform, Span<uint> pixels)
        where T : unmanaged
    {
        if (typeof(T) == typeof(int))
        {
            PackColor(MemoryMarshal.Cast<T, int>(first), MemoryMarshal.Cast<T, int>(second), MemoryMarshal.Cast<T, int>(third), transform, pixels);
        }
        else
        {
            PackColor(MemoryMarshal.Cast<T, float>(first), MemoryMarshal.Cast<T, float>(second), MemoryMarshal.Cast<T, float>(third), transform, pixels);
        }
    }

    /// <summary>Replicates grayscale samples across red, green and blue after level shift and rounding.</summary>
    /// <typeparam name="T">Either a reversible integer or an irreversible float.</typeparam>
    /// <param name="samples">The signed grayscale samples.</param>
    /// <param name="pixels">The output pixels.</param>
    private static void PackGray<T>(ReadOnlySpan<T> samples, Span<uint> pixels)
        where T : unmanaged
    {
        var index = 0;
        if (Jpeg2000ByteOrder.UsesVectors(BitConverter.IsLittleEndian, Vector128.IsHardwareAccelerated))
        {
            for (; index <= samples.Length - Vector128<T>.Count; index += Vector128<T>.Count)
            {
                var gray = UnsignedSamples(Vector128.LoadUnsafe(in samples[index]));
                var redGreenBlueAlpha = (gray * Vector128.Create(ReplicateGray)) | Vector128.Create(Opaque);
                redGreenBlueAlpha.StoreUnsafe(ref pixels[index]);
            }
        }

        for (; index < samples.Length; index++)
        {
            pixels[index] = Native(UnsignedSamples(samples[index]) * ReplicateGray | Opaque);
        }
    }

    /// <summary>Packs signed RGB planes or restores the components before packing.</summary>
    /// <typeparam name="T">Either a reversible integer or an irreversible float.</typeparam>
    /// <param name="first">The red or luminance plane.</param>
    /// <param name="second">The green or blue-difference plane.</param>
    /// <param name="third">The blue or red-difference plane.</param>
    /// <param name="transform">Whether to undo the component transform.</param>
    /// <param name="pixels">The output pixels.</param>
    private static void PackColor<T>(ReadOnlySpan<T> first, ReadOnlySpan<T> second, ReadOnlySpan<T> third, bool transform, Span<uint> pixels)
        where T : unmanaged
    {
        var index = 0;
        if (Jpeg2000ByteOrder.UsesVectors(BitConverter.IsLittleEndian, Vector128.IsHardwareAccelerated))
        {
            for (; index <= first.Length - Vector128<T>.Count; index += Vector128<T>.Count)
            {
                var red = Vector128.LoadUnsafe(in first[index]);
                var green = Vector128.LoadUnsafe(in second[index]);
                var blue = Vector128.LoadUnsafe(in third[index]);
                if (transform)
                {
                    RestoreSamples(ref red, ref green, ref blue);
                }

                var redGreenBlueAlpha = UnsignedSamples(red) | (UnsignedSamples(green) << GreenOffset) | (UnsignedSamples(blue) << BlueOffset) | Vector128.Create(Opaque);
                redGreenBlueAlpha.StoreUnsafe(ref pixels[index]);
            }
        }

        for (; index < first.Length; index++)
        {
            pixels[index] = PackOne(first[index], second[index], third[index], transform);
        }
    }

    /// <summary>Converts one signed pixel with the scalar component-transform fallback.</summary>
    /// <typeparam name="T">Either a reversible integer or an irreversible float.</typeparam>
    /// <param name="red">The red or luminance component.</param>
    /// <param name="green">The green or blue-difference component.</param>
    /// <param name="blue">The blue or red-difference component.</param>
    /// <param name="transform">Whether to undo the component transform.</param>
    /// <returns>The packed pixel in native order.</returns>
    private static uint PackOne<T>(T red, T green, T blue, bool transform)
        where T : unmanaged
    {
        if (transform)
        {
            RestoreSamples(ref red, ref green, ref blue);
        }

        return Native(UnsignedSamples(red) | (UnsignedSamples(green) << GreenOffset) | (UnsignedSamples(blue) << BlueOffset) | Opaque);
    }

    /// <summary>Level-shifts a scalar sample in its native representation.</summary>
    /// <typeparam name="T">Either a reversible integer or an irreversible float.</typeparam>
    /// <param name="sample">The signed sample.</param>
    /// <returns>The unsigned channel value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint UnsignedSamples<T>(T sample)
        where T : unmanaged => typeof(T) == typeof(int) ? Unsigned(Unsafe.As<T, int>(ref sample)) : Unsigned(Unsafe.As<T, float>(ref sample));

    /// <summary>Level-shifts a vector of samples in its native representation.</summary>
    /// <typeparam name="T">Either a reversible integer or an irreversible float.</typeparam>
    /// <param name="samples">The signed samples.</param>
    /// <returns>The unsigned channel values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> UnsignedSamples<T>(Vector128<T> samples)
        where T : unmanaged => typeof(T) == typeof(int) ? Unsigned(samples.AsInt32()) : Unsigned(samples.AsSingle());
}
