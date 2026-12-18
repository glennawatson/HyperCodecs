// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.IO.Compression;

namespace HyperCodecs.Mac.Tests;

/// <summary>Writes small PNG files whose color type is fixed, which an encoder that picks the smallest form does not promise.</summary>
internal static class PngSamples
{
    /// <summary>The PNG color type of red, green, blue and alpha.</summary>
    internal const byte RedGreenBlueAlpha = 6;

    /// <summary>The PNG color type of gray and alpha.</summary>
    internal const byte GrayAlpha = 4;

    /// <summary>The bits of one sample.</summary>
    private const byte Depth = 8;

    /// <summary>The bytes of the header chunk's data.</summary>
    private const int HeaderBytes = 13;

    /// <summary>Where the header holds the height.</summary>
    private const int HeightAt = 4;

    /// <summary>Where the header holds the bit depth.</summary>
    private const int DepthAt = 8;

    /// <summary>Where the header holds the color type.</summary>
    private const int ColorTypeAt = 9;

    /// <summary>The reversed CRC-32 polynomial of the PNG standard.</summary>
    private const uint Polynomial = 0xEDB88320;

    /// <summary>Gets the signature every PNG file starts with.</summary>
    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Writes a PNG with unfiltered rows.</summary>
    /// <param name="samples">The samples of every pixel, row by row.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="colorType">The PNG color type.</param>
    /// <returns>The file.</returns>
    internal static byte[] Write(byte[] samples, int width, int height, byte colorType)
    {
        var header = new byte[HeaderBytes];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(HeightAt), height);
        header[DepthAt] = Depth;
        header[ColorTypeAt] = colorType;

        var rowBytes = samples.Length / height;
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, true))
        {
            for (var row = 0; row < height; row++)
            {
                zlib.WriteByte(0);
                zlib.Write(samples, row * rowBytes, rowBytes);
            }
        }

        using var file = new MemoryStream();
        file.Write(Signature);
        Chunk(file, "IHDR"u8, header);
        Chunk(file, "IDAT"u8, compressed.ToArray());
        Chunk(file, "IEND"u8, []);
        return file.ToArray();
    }

    /// <summary>Writes one chunk with its length and checksum.</summary>
    /// <param name="file">The file.</param>
    /// <param name="type">The chunk type.</param>
    /// <param name="data">The chunk data.</param>
    private static void Chunk(MemoryStream file, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[sizeof(uint)];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        file.Write(number);
        file.Write(type);
        file.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(number, ~Update(Update(uint.MaxValue, type), data));
        file.Write(number);
    }

    /// <summary>Adds bytes to a running CRC-32.</summary>
    /// <param name="crc">The checksum so far.</param>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The new checksum.</returns>
    private static uint Update(uint crc, ReadOnlySpan<byte> bytes)
    {
        foreach (var value in bytes)
        {
            crc ^= value;
            for (var bit = 0; bit < Depth; bit++)
            {
                crc = (crc >> 1) ^ (Polynomial & (0U - (crc & 1)));
            }
        }

        return crc;
    }
}
