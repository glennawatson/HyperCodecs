// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Bmp;
using HyperCodecs.Images.Tga;

namespace HyperCodecs.Images.Dds;

/// <summary>Converts DDS packed RGB, luminance, and alpha rows to RGBA.</summary>
internal static class DdsPixelRows
{
    /// <summary>Decodes an uncompressed mipmap level, skipping row padding.</summary>
    /// <param name="source">The stored level.</param>
    /// <param name="destination">The packed RGBA output.</param>
    /// <param name="level">The checked level geometry and pitch.</param>
    /// <param name="masks">The source channel masks.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void Decode(ReadOnlySpan<byte> source, Span<byte> destination, DdsLevel level, in DdsMasks masks, CancellationToken cancellationToken)
    {
        var rowBytes = level.Size.Width * masks.Bytes;
        var destinationBytes = level.Size.Width * ImageSize.PixelBytes;
        var red = DdsMaskChannel.Create(masks.Red);
        var green = DdsMaskChannel.Create(masks.Green);
        var blue = DdsMaskChannel.Create(masks.Blue);
        var alpha = DdsMaskChannel.Create(masks.Alpha);
        for (var row = 0; row < level.Size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var input = source.Slice(row * level.Pitch, rowBytes);
            var output = destination.Slice(row * destinationBytes, destinationBytes);
            if (masks == DdsMasks.RedGreenBlueAlpha8)
            {
                input.CopyTo(output);
            }
            else if (masks == DdsMasks.BlueGreenRedAlpha8)
            {
                TgaBlueGreenRed.SwapRedBlue(input, output);
            }
            else if (masks == DdsMasks.BlueGreenRed24 || masks == DdsMasks.BlueGreenRedUnused8)
            {
                BmpBlueGreenRedRows.Decode(input, output, masks.Bytes, BmpBlueGreenRedRows.IsShuffleAccelerated);
            }
            else
            {
                DecodeMasked(input, output, masks.Bytes, red, green, blue, alpha);
            }
        }
    }

    /// <summary>Expands channels from a general contiguous-mask layout.</summary>
    /// <param name="source">The packed input row.</param>
    /// <param name="destination">The packed RGBA row.</param>
    /// <param name="bytes">The source bytes per pixel.</param>
    /// <param name="red">The red extraction parameters.</param>
    /// <param name="green">The green extraction parameters.</param>
    /// <param name="blue">The blue extraction parameters.</param>
    /// <param name="alpha">The alpha extraction parameters.</param>
    private static void DecodeMasked(ReadOnlySpan<byte> source, Span<byte> destination, int bytes, DdsMaskChannel red, DdsMaskChannel green, DdsMaskChannel blue, DdsMaskChannel alpha)
    {
        while (!destination.IsEmpty)
        {
            var pixel = ReadPixel(source, bytes);
            destination[0] = red.Extract(pixel, 0);
            destination[1] = green.Extract(pixel, 0);
            destination[sizeof(ushort)] = blue.Extract(pixel, 0);
            destination[ImageSize.PixelBytes - 1] = alpha.Extract(pixel, byte.MaxValue);
            destination = destination[ImageSize.PixelBytes..];
            source = source[bytes..];
        }
    }

    /// <summary>Reads a little-endian pixel without including padding or adjacent pixels.</summary>
    /// <param name="source">The row beginning with the pixel.</param>
    /// <param name="bytes">The pixel length.</param>
    /// <returns>The packed pixel.</returns>
    private static ulong ReadPixel(ReadOnlySpan<byte> source, int bytes) => bytes switch
    {
        1 => source[0],
        sizeof(ushort) => BinaryPrimitives.ReadUInt16LittleEndian(source),
        DdsMasks.RedGreenBlue24Bytes => (uint)BinaryPrimitives.ReadUInt16LittleEndian(source) | ((uint)source[sizeof(ushort)] << DdsBlockColor.BlueShift),
        sizeof(uint) => BinaryPrimitives.ReadUInt32LittleEndian(source),
        _ => BinaryPrimitives.ReadUInt64LittleEndian(source),
    };
}
