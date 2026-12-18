// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using HyperCodecs.Compat;

namespace HyperCodecs.Images;

/// <summary>Resamples pairs of four-byte pixels on AVX2.</summary>
internal static class BilinearColor256
{
    /// <summary>The lane selection that copies each pixel's alpha within its own four-channel group.</summary>
    private const byte BroadcastAlpha = 0xFF;

    /// <summary>The lane mask that selects just the two alpha channels.</summary>
    private const byte AlphaChannels = 0x88;

    /// <summary>Alpha at or below half a byte step quantizes to zero.</summary>
    private const float TransparentLimit = 0.5F;

    /// <summary>The byte shuffle that packs the four channels in each 128-bit half.</summary>
    private static readonly Vector256<byte> PackIndices =
        Vector256.Create(Vector128.Create((byte)0, 0x4, 0x8, 0xC, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF));

    /// <summary>Processes complete pairs, leaving any trailing pixel to the caller.</summary>
    /// <param name="top">The first source row.</param>
    /// <param name="bottom">The second source row.</param>
    /// <param name="columns">The horizontal contributors for all destination pixels.</param>
    /// <param name="destination">The destination pixels in pairs.</param>
    /// <param name="vertical">The weight of the second row.</param>
    /// <param name="straightAlpha">Whether to alpha-weight the red, green and blue samples.</param>
    /// <returns>The number of complete pixels written.</returns>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static int Write(ReadOnlySpan<uint> top, ReadOnlySpan<uint> bottom, ReadOnlySpan<BilinearSample> columns, Span<ulong> destination, float vertical, bool straightAlpha)
    {
        const int Pair = 2;
        var rowWeight = Vector256.Create(vertical);
        var offset = 0;
        for (var index = 0; index < destination.Length; index++)
        {
            ref readonly var left = ref columns[offset];
            ref readonly var right = ref columns[offset + 1];
            var horizontal = Vector256.Create(Vector128.Create(left.Weight), Vector128.Create(right.Weight));
            var first = BilinearVectors.LinearInterpolation(Load(top[left.First], top[right.First], straightAlpha), Load(top[left.Second], top[right.Second], straightAlpha), horizontal);
            var second = BilinearVectors.LinearInterpolation(Load(bottom[left.First], bottom[right.First], straightAlpha), Load(bottom[left.Second], bottom[right.Second], straightAlpha), horizontal);
            var samples = BilinearVectors.LinearInterpolation(first, second, rowWeight);
            destination[index] = Pack(straightAlpha ? Unweight(samples) : samples);
            offset += Pair;
        }

        return offset;
    }

    /// <summary>Widens two adjacent output pixels' source samples to eight interpolation lanes.</summary>
    /// <param name="left">The first packed input pixel.</param>
    /// <param name="right">The second packed input pixel.</param>
    /// <param name="straightAlpha">Whether to alpha-weight the color channels.</param>
    /// <returns>The unpacked samples.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<float> Load(uint left, uint right, bool straightAlpha)
    {
        const int BitsPerByte = 8;
        const int BitsPerPixel = sizeof(uint) * BitsPerByte;
        var packed = Vector128.CreateScalarUnsafe(left | ((ulong)right << BitsPerPixel));
        var samples = Vector256.ConvertToSingle(Avx2.ConvertToVector256Int32(packed.AsByte()));
        if (!straightAlpha)
        {
            return samples;
        }

        var alpha = Avx.Shuffle(samples, samples, BroadcastAlpha);
        return samples * Avx.Blend(alpha, Vector256<float>.One, AlphaChannels);
    }

    /// <summary>Restores straight alpha independently in the two pixel groups.</summary>
    /// <param name="samples">The weighted colors and alpha channels.</param>
    /// <returns>The straight samples, with fully transparent pixels set to zero.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<float> Unweight(Vector256<float> samples)
    {
        var alpha = Avx.Shuffle(samples, samples, BroadcastAlpha);
        var visible = Vector256.GreaterThan(alpha, Vector256.Create(TransparentLimit));
        var divisor = Vector256.ConditionalSelect(visible, Avx.Blend(alpha, Vector256<float>.One, AlphaChannels), Vector256<float>.One);
        var colors = Vector256.Min(samples / divisor, Vector256.Create((float)byte.MaxValue));
        return colors & visible;
    }

    /// <summary>Quantizes two RGBA groups and joins their packed bytes.</summary>
    /// <param name="samples">The samples in packed pixel order.</param>
    /// <returns>The two quantized pixels.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Pack(Vector256<float> samples)
    {
        var integer = Vector256.ConvertToInt32Native(Vector256.Round(samples));
        var packed = Avx2.Shuffle(integer.AsByte(), PackIndices);
        return VectorZip.LowerDoubleWords(packed.GetLower(), packed.GetUpper()).AsUInt64().ToScalar();
    }
}
