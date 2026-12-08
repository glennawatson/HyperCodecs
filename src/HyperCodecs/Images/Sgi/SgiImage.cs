// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Sgi;

/// <summary>Decodes bottom-up SGI channel planes into top-down RGBA8.</summary>
internal static class SgiImage
{
    /// <summary>The byte offset of the blue channel in an RGBA pixel.</summary>
    private const int BlueChannel = 2;

    /// <summary>Decodes the image into caller-owned packed pixels.</summary>
    /// <param name="source">The encoded SGI image.</param>
    /// <param name="destination">The caller's packed RGBA8 buffer.</param>
    /// <param name="cancellationToken">Cancels image parsing and reconstruction.</param>
    /// <returns>The decoded dimensions.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The destination cannot hold the decoded image.</exception>
    internal static ImageSize Decode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var header = SgiHeader.Read(source, cancellationToken);
        var byteCount = header.Size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, byteCount, nameof(destination));

        var tableBytes = ValidateRows(source, header);
        if (!header.RunLengthEncoded && header.SampleBytes == 1)
        {
            DecodeBytePlanes(source[SgiHeader.Length..], destination[..byteCount], header, cancellationToken);
        }
        else
        {
            DecodeRows(source, destination[..byteCount], header, tableBytes, cancellationToken);
        }

        return header.Size;
    }

    /// <summary>Checks the file contains the planar samples or both offset tables.</summary>
    /// <param name="source">The encoded SGI image.</param>
    /// <param name="header">The validated layout.</param>
    /// <returns>The length of one offset table in bytes, or zero for verbatim storage.</returns>
    /// <exception cref="InvalidDataException">The samples or tables are truncated.</exception>
    private static int ValidateRows(ReadOnlySpan<byte> source, SgiHeader header)
    {
        var rows = header.Size.Height * header.Channels;
        var tableBytes = header.RunLengthEncoded ? rows * sizeof(uint) : 0;
        var storedBytes = header.RunLengthEncoded ? tableBytes * sizeof(ushort) : (long)rows * header.Size.Width * header.SampleBytes;
        if (storedBytes > source.Length - SgiHeader.Length)
        {
            throw new InvalidDataException("The SGI image data or run-length tables are truncated.");
        }

        return tableBytes;
    }

    /// <summary>Interleaves verbatim byte planes with one pass over the output.</summary>
    /// <param name="source">The complete channel-major samples after the SGI header.</param>
    /// <param name="destination">The top-down packed output.</param>
    /// <param name="header">The validated layout.</param>
    /// <param name="cancellationToken">Cancels reconstruction.</param>
    private static void DecodeBytePlanes(ReadOnlySpan<byte> source, Span<byte> destination, SgiHeader header, CancellationToken cancellationToken)
    {
        var (width, height) = header.Size;
        var planeBytes = width * height;
        var rowBytes = width * ImageSize.PixelBytes;
        for (var y = 0; y < height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var offset = (height - 1 - y) * width;
            var red = source.Slice(offset, width);
            var green = header.Channels == 1 ? red : source.Slice(offset + planeBytes, width);
            var blue = header.Channels == 1 ? red : source.Slice(offset + planeBytes + planeBytes, width);
            var alpha = header.Channels == ImageSize.PixelBytes ? source.Slice(offset + (SgiHeader.RedGreenBlueChannels * planeBytes), width) : [];
            PlanarRedGreenBlueAlpha8.Write(red, green, blue, alpha, destination.Slice(y * rowBytes, rowBytes));
        }
    }

    /// <summary>Interleaves the compressed or wide channel planes one destination row at a time.</summary>
    /// <param name="source">The encoded SGI image.</param>
    /// <param name="destination">The packed output.</param>
    /// <param name="header">The validated layout.</param>
    /// <param name="tableBytes">The size of one run-length table, or zero for verbatim storage.</param>
    /// <param name="cancellationToken">Cancels reconstruction.</param>
    private static void DecodeRows(ReadOnlySpan<byte> source, Span<byte> destination, SgiHeader header, int tableBytes, CancellationToken cancellationToken)
    {
        var (width, height) = header.Size;
        var rowBytes = width * ImageSize.PixelBytes;
        var sourceRowBytes = width * header.SampleBytes;
        for (var y = 0; y < height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = destination.Slice(y * rowBytes, rowBytes);
            var sourceY = height - 1 - y;
            for (var channel = 0; channel < header.Channels; channel++)
            {
                var samples = GetRow(source, (channel * height) + sourceY, sourceRowBytes, tableBytes);
                if (header.RunLengthEncoded)
                {
                    SgiSamples.Expand(samples, row[channel..], width, header.SampleBytes, cancellationToken);
                }
                else
                {
                    SgiSamples.Copy(samples, row[channel..], header.SampleBytes);
                }
            }

            CompletePixels(row, header.Channels);
        }
    }

    /// <summary>Finds a planar row and validates its encoded bounds.</summary>
    /// <param name="source">The encoded SGI image.</param>
    /// <param name="index">The row index in channel-major order.</param>
    /// <param name="rowBytes">The length of one verbatim row.</param>
    /// <param name="tableBytes">The length of one run-length table, or zero for verbatim storage.</param>
    /// <returns>The encoded row bytes.</returns>
    /// <exception cref="InvalidDataException">The row points outside the image data.</exception>
    private static ReadOnlySpan<byte> GetRow(ReadOnlySpan<byte> source, int index, int rowBytes, int tableBytes)
    {
        if (tableBytes == 0)
        {
            return source.Slice(SgiHeader.Length + (index * rowBytes), rowBytes);
        }

        var entry = SgiHeader.Length + (index * sizeof(uint));
        var offset = BinaryPrimitives.ReadUInt32BigEndian(source[entry..]);
        var length = BinaryPrimitives.ReadUInt32BigEndian(source[(entry + tableBytes)..]);
        var firstRowOffset = SgiHeader.Length + (tableBytes * sizeof(ushort));
        if (offset < firstRowOffset || offset > source.Length || length > source.Length - offset)
        {
            throw new InvalidDataException("An SGI run-length row lies outside the image data.");
        }

        return source.Slice((int)offset, (int)length);
    }

    /// <summary>Fills the channels absent from a grayscale or RGB row.</summary>
    /// <param name="row">The packed output row.</param>
    /// <param name="channels">The number of channels in the source.</param>
    private static void CompletePixels(Span<byte> row, int channels)
    {
        if (channels == ImageSize.PixelBytes)
        {
            return;
        }

        if (channels == 1)
        {
            for (var position = 0; position < row.Length; position += ImageSize.PixelBytes)
            {
                row[position + 1] = row[position];
                row[position + BlueChannel] = row[position];
            }
        }

        for (var position = SgiHeader.RedGreenBlueChannels; position < row.Length; position += ImageSize.PixelBytes)
        {
            row[position] = byte.MaxValue;
        }
    }
}
