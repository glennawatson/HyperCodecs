// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Images.Pict;

/// <summary>Writes standalone extended PICT 2 files with opaque RGB pixels.</summary>
internal static class PictEncoder
{
    /// <summary>The biggest unpacked rowBytes that uses a one-byte packed row length.</summary>
    private const int ByteLengthStrideLimit = 250;

    /// <summary>The word that terminates a version 2 picture.</summary>
    private const ushort EndPicture = 0x00FF;

    /// <summary>Appends one DirectBitsRect image, discarding input alpha without modifying RGB.</summary>
    /// <param name="pixels">The exact packed, top-down RGBA8 source checked by the dispatcher.</param>
    /// <param name="size">The dimensions, at most 4095 columns and 32767 rows.</param>
    /// <param name="destination">The writer that receives the file.</param>
    /// <param name="cancellationToken">Cancels encoding before the header and between rows.</param>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions do not fit a single QuickDraw PixMap.</exception>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, PictEncoderHeader.MaximumWidth);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Height, short.MaxValue);
        cancellationToken.ThrowIfCancellationRequested();
        PictEncoderHeader.Write(destination, size);
        var pad = 0;
        if (size.Width == 1)
        {
            WriteSingleColumn(pixels, destination, cancellationToken);
        }
        else
        {
            pad = WritePackedRows(pixels, size.Width, destination, cancellationToken) & 1;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var end = destination.GetSpan(pad + sizeof(ushort));
        end[..pad].Clear();
        BinaryPrimitives.WriteUInt16BigEndian(end[pad..], EndPicture);
        destination.Advance(pad + sizeof(ushort));
    }

    /// <summary>Writes the padded RGB pixels required when rowBytes is less than eight.</summary>
    /// <param name="pixels">The top-down one-column RGBA source.</param>
    /// <param name="destination">The writer positioned at the first row.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    private static void WriteSingleColumn(ReadOnlySpan<byte> pixels, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = destination.GetSpan(ImageSize.PixelBytes);
            row[0] = 0;
            pixels[..PictEncoderHeader.ComponentCount].CopyTo(row[1..]);
            destination.Advance(ImageSize.PixelBytes);
            pixels = pixels[ImageSize.PixelBytes..];
        }
    }

    /// <summary>Writes separately compressed red, green and blue planes for each row.</summary>
    /// <param name="pixels">The top-down RGBA pixels.</param>
    /// <param name="width">The number of samples in one plane of a scan line.</param>
    /// <param name="destination">The writer positioned at the first row.</param>
    /// <param name="cancellationToken">Cancels before processing each scan line.</param>
    /// <returns>The byte count of the prefixed raster, for aligning the end operation code.</returns>
    private static int WritePackedRows(ReadOnlySpan<byte> pixels, int width, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        var stride = width * ImageSize.PixelBytes;
        var prefix = stride > ByteLengthStrideLimit ? sizeof(ushort) : 1;
        var maximum = prefix + (PictEncoderHeader.ComponentCount * PictPackBitsWriter.MaximumLength(width));
        var planes = ArrayPool<byte>.Shared.Rent(width * PictEncoderHeader.ComponentCount);
        try
        {
            var red = planes.AsSpan(0, width);
            var green = planes.AsSpan(width, width);
            var blue = planes.AsSpan(width + width, width);
            var total = 0;
            for (var offset = 0; offset < pixels.Length; offset += stride)
            {
                cancellationToken.ThrowIfCancellationRequested();
                PictEncoderPlanes.Split(pixels.Slice(offset, stride), red, green, blue);
                var count = WritePackedRow(destination.GetSpan(maximum), prefix, red, green, blue);
                destination.Advance(count);
                total += count;
            }

            return total;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(planes);
        }
    }

    /// <summary>Encodes three planes with a single packed byte count for the scan line.</summary>
    /// <param name="row">The space for the largest possible packed scan line.</param>
    /// <param name="prefix">The size of its byte-count field, one or two bytes.</param>
    /// <param name="red">The red samples.</param>
    /// <param name="green">The green samples.</param>
    /// <param name="blue">The blue samples.</param>
    /// <returns>The encoded scan line size including its byte count.</returns>
    private static int WritePackedRow(Span<byte> row, int prefix, ReadOnlySpan<byte> red, ReadOnlySpan<byte> green, ReadOnlySpan<byte> blue)
    {
        var length = PictPackBitsWriter.Pack(red, row[prefix..]);
        length += PictPackBitsWriter.Pack(green, row[(prefix + length)..]);
        length += PictPackBitsWriter.Pack(blue, row[(prefix + length)..]);
        if (prefix == 1)
        {
            row[0] = (byte)length;
        }
        else
        {
            BinaryPrimitives.WriteUInt16BigEndian(row, (ushort)length);
        }

        return prefix + length;
    }
}
