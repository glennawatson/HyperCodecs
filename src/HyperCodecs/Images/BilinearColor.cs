// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace HyperCodecs.Images;

/// <summary>Resamples four-byte pixels, accounting for straight alpha when present.</summary>
internal static class BilinearColor
{
    /// <summary>The alpha position in either four-channel layout.</summary>
    private const int Alpha = ImageSize.PixelBytes - 1;

    /// <summary>Half a byte step rounds to zero with ties to even.</summary>
    private const float TransparentLimit = 0.5F;

    /// <summary>Writes the resampled four-byte pixels for an output row tile.</summary>
    /// <param name="top">The first input row.</param>
    /// <param name="bottom">The second input row.</param>
    /// <param name="columns">The column contributors.</param>
    /// <param name="destination">The packed output pixels.</param>
    /// <param name="vertical">The weight of the second row.</param>
    /// <param name="straightAlpha">Whether to alpha-weight the color channels.</param>
    /// <param name="vectorize">Whether hardware vectors are available.</param>
    internal static void Write(ReadOnlySpan<byte> top, ReadOnlySpan<byte> bottom, ReadOnlySpan<BilinearSample> columns, Span<byte> destination, float vertical, bool straightAlpha, bool vectorize)
    {
        if (vectorize)
        {
            WriteHardware(MemoryMarshal.Cast<byte, uint>(top), MemoryMarshal.Cast<byte, uint>(bottom), columns, MemoryMarshal.Cast<byte, uint>(destination), vertical, straightAlpha);
            return;
        }

        foreach (ref readonly var column in columns)
        {
            var (first, second, weight) = column;
            var offset = first * ImageSize.PixelBytes;
            var next = second * ImageSize.PixelBytes;
            WritePixel(top[offset..], top[next..], bottom[offset..], bottom[next..], destination[..ImageSize.PixelBytes], new(weight, vertical), straightAlpha);
            destination = destination[ImageSize.PixelBytes..];
        }
    }

    /// <summary>Processes pairs of pixels on AVX2 before handling any remaining pixel.</summary>
    /// <param name="top">The first row.</param>
    /// <param name="bottom">The second row.</param>
    /// <param name="columns">The column contributors.</param>
    /// <param name="destination">The packed output.</param>
    /// <param name="vertical">The weight of the second row.</param>
    /// <param name="straightAlpha">Whether to alpha-weight the color channels.</param>
    private static void WriteHardware(ReadOnlySpan<uint> top, ReadOnlySpan<uint> bottom, ReadOnlySpan<BilinearSample> columns, Span<uint> destination, float vertical, bool straightAlpha)
    {
        if (Avx2.IsSupported)
        {
            var paired = BilinearColor256.Write(top, bottom, columns, MemoryMarshal.Cast<uint, ulong>(destination), vertical, straightAlpha);
            columns = columns[paired..];
            destination = destination[paired..];
        }

        if (!destination.IsEmpty)
        {
            WriteVectors(top, bottom, columns, destination, vertical, straightAlpha);
        }
    }

    /// <summary>Filters the four channels in parallel and packs them directly into the destination.</summary>
    /// <param name="top">The first row.</param>
    /// <param name="bottom">The second row.</param>
    /// <param name="columns">The column contributors.</param>
    /// <param name="destination">The packed output.</param>
    /// <param name="vertical">The weight of the second row.</param>
    /// <param name="straightAlpha">Whether to alpha-weight the color channels.</param>
    private static void WriteVectors(ReadOnlySpan<uint> top, ReadOnlySpan<uint> bottom, ReadOnlySpan<BilinearSample> columns, Span<uint> destination, float vertical, bool straightAlpha)
    {
        var rowWeight = Vector128.Create(vertical);
        for (var index = 0; index < destination.Length; index++)
        {
            var (first, second, weight) = columns[index];
            var columnWeight = Vector128.Create(weight);
            var topBlend = BilinearVectors.LinearInterpolation(Load(top[first], straightAlpha), Load(top[second], straightAlpha), columnWeight);
            var bottomBlend = BilinearVectors.LinearInterpolation(Load(bottom[first], straightAlpha), Load(bottom[second], straightAlpha), columnWeight);
            var value = BilinearVectors.LinearInterpolation(topBlend, bottomBlend, rowWeight);
            destination[index] = straightAlpha ? PackStraight(value) : BilinearVectors.Pack(value);
        }
    }

    /// <summary>Unpacks one pixel, multiplying its color by alpha for straight-alpha interpolation.</summary>
    /// <param name="pixel">The packed sample bytes.</param>
    /// <param name="straightAlpha">Whether to alpha-weight the color channels.</param>
    /// <returns>The interpolation inputs in channel order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> Load(uint pixel, bool straightAlpha)
    {
        var bytes = Vector128.CreateScalarUnsafe(pixel).AsByte();
        var samples = Vector128.ConvertToSingle(Vector128.WidenLower(Vector128.WidenLower(bytes)).AsInt32());
        return straightAlpha ? samples.WithElement(Alpha, 1) * Vector128.Create(samples.GetElement(Alpha)) : samples;
    }

    /// <summary>Unpremultiplies filtered colors and quantizes the output channels.</summary>
    /// <param name="samples">The weighted color channels and unrounded alpha.</param>
    /// <returns>The output pixel, or transparent black when alpha rounds to zero.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint PackStraight(Vector128<float> samples)
    {
        var alpha = samples.GetElement(Alpha);
        return alpha <= TransparentLimit
            ? 0
            : BilinearVectors.Pack(Vector128.Min((samples / Vector128.Create(alpha)).WithElement(Alpha, alpha), Vector128.Create((float)byte.MaxValue)));
    }

    /// <summary>Interpolates one pixel on machines without hardware vectors.</summary>
    /// <param name="topLeft">The first sample in the first row.</param>
    /// <param name="topRight">The second sample in the first row.</param>
    /// <param name="bottomLeft">The first sample in the second row.</param>
    /// <param name="bottomRight">The second sample in the second row.</param>
    /// <param name="destination">The four output channels.</param>
    /// <param name="weight">The two interpolation weights.</param>
    /// <param name="straightAlpha">Whether to alpha-weight the color channels.</param>
    private static void WritePixel(
        ReadOnlySpan<byte> topLeft,
        ReadOnlySpan<byte> topRight,
        ReadOnlySpan<byte> bottomLeft,
        ReadOnlySpan<byte> bottomRight,
        Span<byte> destination,
        SampleWeights weight,
        bool straightAlpha)
    {
        var alpha = straightAlpha ? weight.Blend(topLeft[Alpha], topRight[Alpha], bottomLeft[Alpha], bottomRight[Alpha]) : 1F;
        if (alpha <= TransparentLimit)
        {
            destination.Clear();
            return;
        }

        var colorChannels = straightAlpha ? Alpha : ImageSize.PixelBytes;
        var topLeftAlpha = straightAlpha ? topLeft[Alpha] : 1;
        var topRightAlpha = straightAlpha ? topRight[Alpha] : 1;
        var bottomLeftAlpha = straightAlpha ? bottomLeft[Alpha] : 1;
        var bottomRightAlpha = straightAlpha ? bottomRight[Alpha] : 1;
        for (var channel = 0; channel < colorChannels; channel++)
        {
            var sample = weight.Blend(topLeft[channel] * topLeftAlpha, topRight[channel] * topRightAlpha, bottomLeft[channel] * bottomLeftAlpha, bottomRight[channel] * bottomRightAlpha);
            destination[channel] = (byte)MathF.Round(Math.Min(sample / alpha, byte.MaxValue));
        }

        if (straightAlpha)
        {
            destination[Alpha] = (byte)MathF.Round(alpha);
        }
    }

    /// <summary>The contributions of the right and bottom neighbours.</summary>
    /// <param name="Horizontal">The right neighbour weight.</param>
    /// <param name="Vertical">The bottom neighbour weight.</param>
    private readonly record struct SampleWeights(float Horizontal, float Vertical)
    {
        /// <summary>Interpolates four samples in row order.</summary>
        /// <param name="topLeft">The first sample.</param>
        /// <param name="topRight">The second sample.</param>
        /// <param name="bottomLeft">The third sample.</param>
        /// <param name="bottomRight">The fourth sample.</param>
        /// <returns>The interpolated value before quantization.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal float Blend(float topLeft, float topRight, float bottomLeft, float bottomRight) =>
            float.Lerp(float.Lerp(topLeft, topRight, Horizontal), float.Lerp(bottomLeft, bottomRight, Horizontal), Vertical);
    }
}
