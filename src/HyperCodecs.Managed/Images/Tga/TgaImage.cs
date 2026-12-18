// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Tga;

/// <summary>Reads original and revision 2.0 Truevision TGA images.</summary>
internal static class TgaImage
{
    /// <summary>Recognizes the TGA 2.0 footer or a supported signatureless TGA layout.</summary>
    /// <param name="source">The encoded image.</param>
    /// <returns>Whether the data matches TGA.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source) =>
        TgaFooter.Matches(source) || TgaHeader.TryRead(source, out _);

    /// <summary>Reads the raster dimensions without reading the pixel data.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The image dimensions.</returns>
    internal static ImageSize GetSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ReadHeader(source).Size;
    }

    /// <summary>Decodes the raster to top-down, straight-alpha RGBA pixels.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="destination">The reusable packed RGBA output.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded dimensions.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The destination cannot hold the RGBA raster.</exception>
    internal static ImageSize Decode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var header = ReadHeader(source);
        var length = header.Size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));

        var footer = TgaFooter.Read(source, header);
        var palette = source.Slice(header.Palette.Offset, header.Palette.ByteCount);
        var samples = new TgaSamples(header, footer.Alpha, palette);
        var packets = new TgaPackets(source[header.PixelOffset..footer.PixelEnd], samples, header);
        WriteRaster(ref packets, MemoryMarshal.Cast<byte, uint>(destination[..length]), header, cancellationToken);
        return header.Size;
    }

    /// <summary>Reads the supported sample layout or rejects the file.</summary>
    /// <param name="source">The encoded image.</param>
    /// <returns>The validated layout.</returns>
    /// <exception cref="InvalidDataException">The header does not describe a supported image.</exception>
    private static TgaHeader ReadHeader(ReadOnlySpan<byte> source) =>
        TgaHeader.TryRead(source, out var header)
            ? header
            : throw new InvalidDataException("Invalid or unsupported TGA header.");

    /// <summary>Walks scanlines in file order and writes them at their display positions.</summary>
    /// <param name="packets">The reader for the storage-order pixels.</param>
    /// <param name="destination">The packed output pixels.</param>
    /// <param name="header">The image dimensions and storage order.</param>
    /// <param name="cancellationToken">Cancels decoding between scanlines.</param>
    private static void WriteRaster(ref TgaPackets packets, Span<uint> destination, in TgaHeader header, CancellationToken cancellationToken)
    {
        var (width, height) = header.Size;
        var step = header.RowStep;
        for (var pass = 0; pass < step; pass++)
        {
            for (var row = pass; row < height; row += step)
            {
                cancellationToken.ThrowIfCancellationRequested();
                packets.WriteRow(destination.Slice((header.TopDown ? row : height - 1 - row) * width, width), header.RightToLeft);
            }
        }
    }
}
