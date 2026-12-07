// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.IO.Compression;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Tests;

/// <summary>Reads PNG scanlines without reducing the sample precision or applying the palette.</summary>
internal static class PngWireSamples
{
    /// <summary>The byte count before the first chunk.</summary>
    internal const int SignatureLength = 8;

    /// <summary>Inflates the exact IDAT bytes with the stream inflater.</summary>
    /// <param name="png">The encoded PNG.</param>
    /// <param name="header">The parsed IHDR.</param>
    /// <param name="cancellationToken">Cancels chunk collection.</param>
    /// <returns>The filtered scanline bytes in file order.</returns>
    /// <exception cref="InvalidDataException">The PNG inflates to more than the expected scanline bytes.</exception>
    internal static byte[] Inflate(ReadOnlySpan<byte> png, out PngHeader header, CancellationToken cancellationToken)
    {
        var position = SignatureLength;
        var chunk = PngChunk.Read(png, ref position, cancellationToken);
        header = PngHeader.Read(chunk.Data(png));
        var compressed = new ArrayBufferWriter<byte>();
        while (position < png.Length)
        {
            chunk = PngChunk.Read(png, ref position, cancellationToken);
            if (chunk.Type == PngChunk.ImageData)
            {
                compressed.Write(chunk.Data(png));
            }
        }

        using var source = new MemoryStream(compressed.WrittenSpan.ToArray(), writable: false);
        using var zlib = new ZLibStream(source, CompressionMode.Decompress);
        var scanlines = new byte[FilteredLength(header)];
        zlib.ReadExactly(scanlines);
        if (zlib.ReadByte() != -1)
        {
            throw new InvalidDataException("Unexpected excess PNG scanline data.");
        }

        return scanlines;
    }

    /// <summary>Totals the wire scanlines and their filter bytes before comparing samples.</summary>
    /// <param name="header">The parsed PNG dimensions and layout.</param>
    /// <returns>The exact size of the uncompressed test raster.</returns>
    private static int FilteredLength(PngHeader header)
    {
        var length = 0;
        foreach (var pass in PngPass.ForImage(header.Interlaced))
        {
            var width = pass.Width(header.Size.Width);
            if (width != 0)
            {
                length = checked(length + (pass.Height(header.Size.Height) * ((int)header.RowBytes(width) + 1)));
            }
        }

        return length;
    }
}
