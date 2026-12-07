// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;

namespace HyperCodecs.Audio;

/// <summary>Converts normalized floats to little-endian PCM16 with ties rounded to even.</summary>
internal static class WavePcm16
{
    /// <summary>The multiplier from unit amplitude to integers.</summary>
    private const float Scale = 32_768F;

    /// <summary>Quantizes a block of interleaved samples.</summary>
    /// <param name="samples">The input in channel order.</param>
    /// <param name="output">The exact output span in bytes.</param>
    internal static void Quantize(ReadOnlySpan<float> samples, Span<byte> output)
    {
        var done = 0;
        if (BitConverter.IsLittleEndian && Vector.IsHardwareAccelerated)
        {
            done = QuantizeVectors(samples, MemoryMarshal.Cast<byte, short>(output));
        }

        for (; done < samples.Length; done++)
        {
            var value = samples[done];
            var pcm = float.IsNaN(value) ? (short)0 : (short)MathF.Round(Math.Clamp(value * Scale, short.MinValue, short.MaxValue));
            BinaryPrimitives.WriteInt16LittleEndian(output[(done * sizeof(short))..], pcm);
        }
    }

    /// <summary>Converts complete hardware vectors and packs the result as signed shorts.</summary>
    /// <param name="samples">The input samples.</param>
    /// <param name="output">The output words.</param>
    /// <returns>The number of samples written.</returns>
    private static int QuantizeVectors(ReadOnlySpan<float> samples, Span<short> output)
    {
        var done = 0;
        for (; done <= samples.Length - Vector<short>.Count; done += Vector<short>.Count)
        {
            var low = Convert(Vector.LoadUnsafe(in samples[done]));
            var high = Convert(Vector.LoadUnsafe(in samples[done + Vector<float>.Count]));
            Vector.Narrow(low, high).StoreUnsafe(ref output[done]);
        }

        return done;
    }

    /// <summary>Scales and rounds one vector with the same clipping as the scalar tail.</summary>
    /// <param name="samples">The source vector.</param>
    /// <returns>Integer samples in signed 16-bit range.</returns>
    private static Vector<int> Convert(Vector<float> samples)
    {
        var scaled = Vector.AndNot(samples, Vector.IsNaN(samples)) * new Vector<float>(Scale);
        var clipped = Vector.ClampNative(scaled, new(short.MinValue), new(short.MaxValue));
        return Vector.ConvertToInt32Native(Vector.Round(clipped));
    }
}
