// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Dds;

/// <summary>Writes the explicit or interpolated channel planes of BC2 through BC5.</summary>
internal static class DdsBlockChannelEncoder
{
    /// <summary>Writes BC2's sixteen explicit four-bit alpha values.</summary>
    /// <param name="pixels">The complete RGBA8 input block.</param>
    /// <param name="destination">The eight-byte alpha plane.</param>
    internal static void WriteExplicitAlpha(ReadOnlySpan<byte> pixels, Span<byte> destination)
    {
        const int rounding = byte.MaxValue / sizeof(ushort);
        ulong alpha = 0;
        for (var index = 0; index < DdsBlockDecoder.Pixels; index++)
        {
            var sample = pixels[(index * ImageSize.PixelBytes) + (ImageSize.PixelBytes - 1)];
            var nibble = (uint)(((sample * DdsBlockDecoder.NibbleMaximum) + rounding) / byte.MaxValue);
            alpha |= (ulong)nibble << (index * DdsBlockDecoder.NibbleBits);
        }

        BinaryPrimitives.WriteUInt64LittleEndian(destination, alpha);
    }

    /// <summary>Writes one interpolated BC3, BC4 or BC5 channel plane.</summary>
    /// <param name="pixels">The complete RGBA8 input block.</param>
    /// <param name="destination">The eight-byte channel plane.</param>
    /// <param name="channel">The source RGBA8 channel.</param>
    /// <param name="signed">Whether the endpoint bytes are signed normalized samples.</param>
    internal static void WriteChannel(ReadOnlySpan<byte> pixels, Span<byte> destination, int channel, bool signed)
    {
        var minimum = byte.MaxValue;
        var maximum = byte.MinValue;
        for (var offset = channel; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            minimum = Math.Min(minimum, pixels[offset]);
            maximum = Math.Max(maximum, pixels[offset]);
        }

        destination[0] = signed ? DdsBlockChannel.ToSignedEndpoint(maximum) : maximum;
        destination[1] = signed ? DdsBlockChannel.ToSignedEndpoint(minimum) : minimum;
        Span<byte> palette = stackalloc byte[DdsBlockChannel.PaletteLength];
        DdsBlockChannel.BuildPalette(destination, signed, palette);
        var indices = GetIndices(pixels, channel, palette);
        var endpoints = (ulong)destination[0] | ((ulong)destination[1] << DdsBlockColor.ByteBits);
        BinaryPrimitives.WriteUInt64LittleEndian(destination, endpoints | (indices << DdsBlockColor.BlueShift));
    }

    /// <summary>Finds the nearest interpolated palette entry for each sample.</summary>
    /// <param name="pixels">The 16 packed source pixels.</param>
    /// <param name="channel">The byte offset of the source channel.</param>
    /// <param name="palette">The eight candidate values.</param>
    /// <returns>The packed three-bit indices.</returns>
    private static ulong GetIndices(ReadOnlySpan<byte> pixels, int channel, ReadOnlySpan<byte> palette)
    {
        ulong indices = 0;
        for (var pixel = 0; pixel < DdsBlockDecoder.Pixels; pixel++)
        {
            var sample = pixels[(pixel * ImageSize.PixelBytes) + channel];
            var closest = 0;
            var best = int.MaxValue;
            for (var entry = 0; entry < palette.Length; entry++)
            {
                var distance = Math.Abs(sample - palette[entry]);
                if (distance >= best)
                {
                    continue;
                }

                best = distance;
                closest = entry;
            }

            indices |= (ulong)closest << (pixel * DdsBlockChannel.IndexBits);
        }

        return indices;
    }
}
