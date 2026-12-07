// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.JpegLs;

/// <summary>Packs reconstructed JPEG-LS components into straight-alpha RGBA8.</summary>
internal static class JpegLsOutput
{
    /// <summary>The blue byte in an RGBA pixel.</summary>
    private const int Blue = 2;

    /// <summary>The alpha byte in an RGBA pixel.</summary>
    private const int Alpha = 3;

    /// <summary>The number of pixels in one packed RGBA8 vector.</summary>
    private const int HalfVectorSamples = 4;

    /// <summary>The number of sixteen-bit samples in one input vector.</summary>
    private const int VectorSamples = 8;

    /// <summary>The RGBA8 mask that sets alpha to opaque.</summary>
    private static readonly Vector128<byte> Opaque = Vector128.Create(0xFF000000U).AsByte();

    /// <summary>Shuffles the first four narrowed grey values to RGBA pixels.</summary>
    private static readonly Vector128<byte> FirstGrey = Vector128.Create((byte)0, 0, 0, 0xFF, 1, 1, 1, 0xFF, 2, 2, 2, 0xFF, 3, 3, 3, 0xFF);

    /// <summary>Shuffles the second four narrowed grey values to RGBA pixels.</summary>
    private static readonly Vector128<byte> SecondGrey = Vector128.Create((byte)4, 4, 4, 0xFF, 5, 5, 5, 0xFF, 6, 6, 6, 0xFF, 7, 7, 7, 0xFF);

    /// <summary>Writes only the channels supplied by this scan into the output row.</summary>
    /// <param name="destination">The destination RGBA row.</param>
    /// <param name="rows">The decoded sample rows.</param>
    /// <param name="scan">The scan component mapping and precision.</param>
    internal static void WriteRow(Span<byte> destination, in JpegLsRows rows, in JpegLsScan scan)
    {
        if (scan.FrameComponents == 1)
        {
            WriteGrey(destination, rows.Current(0)[1..^1], scan.OutputScale);
            return;
        }

        for (var component = 0; component < scan.Channels.Count; component++)
        {
            WriteChannel(destination, rows.Current(component)[1..^1], scan.Channels.GetChannel(component), scan.OutputScale);
        }
    }

    /// <summary>Writes an opaque RGB triplet from each reconstructed grey sample.</summary>
    /// <param name="destination">The destination RGBA row.</param>
    /// <param name="source">The decoded samples.</param>
    /// <param name="scale">The point transform and normalization.</param>
    private static void WriteGrey(Span<byte> destination, ReadOnlySpan<ushort> source, in JpegLsSampleScale scale)
    {
        var column = 0;
        if (scale.Point == 0 && scale.Maximum == byte.MaxValue && Vector128.IsHardwareAccelerated && BitConverter.IsLittleEndian)
        {
            column = WriteGreyVectors(destination, source);
        }

        for (; column < source.Length; column++)
        {
            var target = destination[(column * ImageSize.PixelBytes)..];
            var value = Scale(source[column], scale);
            target[0] = value;
            target[1] = value;
            target[Blue] = value;
            target[Alpha] = byte.MaxValue;
        }
    }

    /// <summary>Packs complete SIMD groups of eight-bit grey samples.</summary>
    /// <param name="destination">The destination RGBA row.</param>
    /// <param name="source">The decoded samples, each within eight bits.</param>
    /// <returns>The number of pixels written.</returns>
    private static int WriteGreyVectors(Span<byte> destination, ReadOnlySpan<ushort> source)
    {
        var column = 0;
        for (; column <= source.Length - VectorSamples; column += VectorSamples)
        {
            var samples = Vector128.Create(source[column..]);
            var narrowed = Vector128.Narrow(samples, samples);
            var first = Vector128.Shuffle(narrowed, FirstGrey) | Opaque;
            var second = Vector128.Shuffle(narrowed, SecondGrey) | Opaque;
            first.CopyTo(destination[(column * ImageSize.PixelBytes)..]);
            second.CopyTo(destination[((column + HalfVectorSamples) * ImageSize.PixelBytes)..]);
        }

        return column;
    }

    /// <summary>Writes one colour channel, setting alpha when red is written.</summary>
    /// <param name="destination">The destination RGBA row.</param>
    /// <param name="source">The decoded samples.</param>
    /// <param name="channel">The destination channel.</param>
    /// <param name="scale">The point transform and normalization.</param>
    private static void WriteChannel(Span<byte> destination, ReadOnlySpan<ushort> source, int channel, in JpegLsSampleScale scale)
    {
        for (var column = 0; column < source.Length; column++)
        {
            var target = destination[(column * ImageSize.PixelBytes)..];
            target[channel] = Scale(source[column], scale);
            if (channel == 0)
            {
                target[Alpha] = byte.MaxValue;
            }
        }
    }

    /// <summary>Maps a sample to the nearest value in the eight-bit output range.</summary>
    /// <param name="value">The reconstructed sample.</param>
    /// <param name="scale">The point transform and normalization.</param>
    /// <returns>The eight-bit channel value.</returns>
    private static byte Scale(ushort value, in JpegLsSampleScale scale)
    {
        var maximum = scale.Maximum;
        var sample = Math.Min(value << scale.Point, maximum);
        return maximum == byte.MaxValue ? (byte)sample : (byte)(((sample * byte.MaxValue) + (maximum >> 1)) / maximum);
    }
}
