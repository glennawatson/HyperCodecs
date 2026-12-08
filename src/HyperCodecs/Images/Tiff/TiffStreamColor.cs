// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Tiff;

/// <summary>Converts stored TIFF byte samples to straight-alpha red-green-blue-alpha.</summary>
internal static class TiffStreamColor
{
    /// <summary>The width of a packed red-green-blue sample.</summary>
    private const int RedGreenBlueBytes = 3;

    /// <summary>Four red-green-blue pixels consume 12 bytes of an overlapping vector load.</summary>
    private const int VectorRedGreenBlueBytes = RedGreenBlueBytes * ImageSize.PixelBytes;

    /// <summary>The shuffle that inserts zeroes in place of each alpha value.</summary>
    private static readonly Vector128<byte> RedGreenBlueToRedGreenBlueAlpha = Vector128.Create(
        (byte)0x00,
        0x01,
        0x02,
        0xFF,
        0x03,
        0x04,
        0x05,
        0xFF,
        0x06,
        0x07,
        0x08,
        0xFF,
        0x09,
        0x0A,
        0x0B,
        0xFF);

    /// <summary>Four opaque alpha channels without depending on the processor's byte order.</summary>
    private static readonly Vector128<byte> OpaqueAlpha = Vector128.Create(
        (byte)0x00,
        0x00,
        0x00,
        0xFF,
        0x00,
        0x00,
        0x00,
        0xFF,
        0x00,
        0x00,
        0x00,
        0xFF,
        0x00,
        0x00,
        0x00,
        0xFF);

    /// <summary>Writes the pixel row as packed straight-alpha red-green-blue-alpha.</summary>
    /// <param name="source">The stored row samples.</param>
    /// <param name="destination">The output row in red-green-blue-alpha order.</param>
    /// <param name="layout">The stored channel meanings.</param>
    internal static void ToRedGreenBlueAlpha(ReadOnlySpan<byte> source, Span<byte> destination, TiffStreamSamples layout)
    {
        if (layout.Channels == RedGreenBlueBytes)
        {
            ExpandRedGreenBlue(source, destination);
        }
        else if (layout.Channels == ImageSize.PixelBytes && !layout.AssociatedAlpha)
        {
            source.CopyTo(destination);
        }
        else
        {
            ExpandSamples(source, destination, layout);
        }
    }

    /// <summary>Expands complete red-green-blue pixels using SIMD where available, then handles the scalar tail.</summary>
    /// <param name="source">A sequence of complete red-green-blue triples.</param>
    /// <param name="destination">The red-green-blue-alpha row with room for all triples.</param>
    private static void ExpandRedGreenBlue(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        if (Vector128.IsHardwareAccelerated)
        {
            while (source.Length >= Vector128<byte>.Count)
            {
                var redGreenBlue = Vector128.Create(source[..Vector128<byte>.Count]);
                (Vector128.Shuffle(redGreenBlue, RedGreenBlueToRedGreenBlueAlpha) | OpaqueAlpha).CopyTo(destination);
                source = source[VectorRedGreenBlueBytes..];
                destination = destination[Vector128<byte>.Count..];
            }
        }

        while (!source.IsEmpty)
        {
            source[..RedGreenBlueBytes].CopyTo(destination);
            destination[RedGreenBlueBytes] = byte.MaxValue;
            source = source[RedGreenBlueBytes..];
            destination = destination[ImageSize.PixelBytes..];
        }
    }

    /// <summary>Expands grayscale or removes alpha premultiplication.</summary>
    /// <param name="source">The stored row.</param>
    /// <param name="destination">The red-green-blue-alpha row.</param>
    /// <param name="layout">The grayscale or associated-alpha layout.</param>
    private static void ExpandSamples(ReadOnlySpan<byte> source, Span<byte> destination, TiffStreamSamples layout)
    {
        var hasAlpha = layout.Channels > layout.ColorChannels;
        while (!source.IsEmpty)
        {
            var alpha = hasAlpha ? source[layout.ColorChannels] : byte.MaxValue;
            var redGreenBlueAlpha = destination[..ImageSize.PixelBytes];
            if (layout.ColorChannels == 1)
            {
                var level = StraightSample(source[0], alpha, layout.AssociatedAlpha);
                redGreenBlueAlpha[..RedGreenBlueBytes].Fill(layout.InvertGray ? (byte)(byte.MaxValue - level) : level);
            }
            else
            {
                for (var channel = 0; channel < RedGreenBlueBytes; channel++)
                {
                    redGreenBlueAlpha[channel] = StraightSample(source[channel], alpha, layout.AssociatedAlpha);
                }
            }

            redGreenBlueAlpha[RedGreenBlueBytes] = alpha;
            source = source[layout.Channels..];
            destination = destination[ImageSize.PixelBytes..];
        }
    }

    /// <summary>Converts one associated color sample back to straight alpha with rounding.</summary>
    /// <param name="sample">The color sample.</param>
    /// <param name="alpha">The pixel's alpha sample.</param>
    /// <param name="associated">Whether the color sample is associated with alpha.</param>
    /// <returns>The straight color sample.</returns>
    private static byte StraightSample(byte sample, byte alpha, bool associated)
    {
        if (!associated)
        {
            return sample;
        }

        return alpha == 0 ? (byte)0 : (byte)Math.Min(byte.MaxValue, ((sample * byte.MaxValue) + (alpha >> 1)) / alpha);
    }
}
