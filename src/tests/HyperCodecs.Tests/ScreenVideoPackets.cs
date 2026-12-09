// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.IO.Compression;

namespace HyperCodecs.Tests;

/// <summary>Builds Screen Video packets and their blocks by hand.</summary>
internal static class ScreenVideoPackets
{
    /// <summary>The format byte flag for the 15-bit and palette colour space.</summary>
    internal const byte Hybrid = 0x10;

    /// <summary>The format byte flag for a block that covers only some lines.</summary>
    internal const byte Difference = 0x04;

    /// <summary>The format byte flag for a block primed by an explicitly named key block.</summary>
    internal const byte PrimeCurrent = 0x02;

    /// <summary>The format byte flag for a block primed by the key block at its own position.</summary>
    internal const byte PrimePrevious = 0x01;

    /// <summary>The header flag that says a palette block follows the header.</summary>
    internal const byte HasPalette = 0x01;

    /// <summary>The header flag that says a second set of blocks follows the first.</summary>
    internal const byte HasIntraFrame = 0x02;

    /// <summary>The bits of a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bits of the image size fields.</summary>
    private const int SizeBits = 12;

    /// <summary>The pixels a block size step covers.</summary>
    private const int BlockStep = 16;

    /// <summary>The bytes of one 24-bit pixel.</summary>
    private const int PixelBytes = 3;

    /// <summary>The offset of the green byte in a pixel.</summary>
    private const int GreenOffset = 1;

    /// <summary>The offset of the red byte in a pixel.</summary>
    private const int RedOffset = 2;

    /// <summary>Gets the bytes of a block that has no data.</summary>
    internal static byte[] Unchanged => [0, 0];

    /// <summary>Builds the four-byte start of a version 1 packet.</summary>
    /// <param name="blockWidth">The block width, a multiple of 16.</param>
    /// <param name="blockHeight">The block height, a multiple of 16.</param>
    /// <param name="imageWidth">The picture width.</param>
    /// <param name="imageHeight">The picture height.</param>
    /// <returns>The header bytes.</returns>
    internal static byte[] Header(int blockWidth, int blockHeight, int imageWidth, int imageHeight)
    {
        var widths = (((blockWidth / BlockStep) - 1) << SizeBits) | imageWidth;
        var heights = (((blockHeight / BlockStep) - 1) << SizeBits) | imageHeight;
        return [(byte)(widths >> ByteBits), (byte)widths, (byte)(heights >> ByteBits), (byte)heights];
    }

    /// <summary>Builds the five-byte start of a version 2 packet.</summary>
    /// <param name="blockWidth">The block width, a multiple of 16.</param>
    /// <param name="blockHeight">The block height, a multiple of 16.</param>
    /// <param name="imageWidth">The picture width.</param>
    /// <param name="imageHeight">The picture height.</param>
    /// <param name="flags">The <see cref="HasPalette"/> and <see cref="HasIntraFrame"/> flags.</param>
    /// <returns>The header bytes.</returns>
    internal static byte[] HeaderVersionTwo(int blockWidth, int blockHeight, int imageWidth, int imageHeight, byte flags) =>
        [.. Header(blockWidth, blockHeight, imageWidth, imageHeight), flags];

    /// <summary>Joins parts into one array.</summary>
    /// <param name="parts">The parts, in order.</param>
    /// <returns>The joined bytes.</returns>
    internal static byte[] Join(params byte[][] parts) => [.. parts.SelectMany(static part => part)];

    /// <summary>Compresses bytes into a zlib stream.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The zlib stream, with its header and Adler-32 trailer.</returns>
    internal static byte[] Compress(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return output.ToArray();
    }

    /// <summary>Wraps data as a block with a size.</summary>
    /// <param name="data">The block's bytes after its size.</param>
    /// <returns>The size, then the data.</returns>
    internal static byte[] Block(byte[] data) => [(byte)(data.Length >> ByteBits), (byte)data.Length, .. data];

    /// <summary>Builds a version 1 block from its pixels.</summary>
    /// <param name="pixels">The blue, green and red bytes of each pixel, bottom line first.</param>
    /// <returns>The block.</returns>
    internal static byte[] PixelBlock(byte[] pixels) => Block(Compress(pixels));

    /// <summary>Builds a version 2 block.</summary>
    /// <param name="flags">The format byte.</param>
    /// <param name="fields">The diff position and priming position bytes that the flags call for.</param>
    /// <param name="compressed">The zlib data.</param>
    /// <returns>The block.</returns>
    internal static byte[] BlockVersionTwo(byte flags, byte[] fields, byte[] compressed) => Block([flags, .. fields, .. compressed]);

    /// <summary>Makes the pixels of a block of one colour.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="blue">The blue byte.</param>
    /// <param name="green">The green byte.</param>
    /// <param name="red">The red byte.</param>
    /// <returns>The blue, green and red bytes of every pixel.</returns>
    internal static byte[] Solid(int width, int height, byte blue, byte green, byte red)
    {
        var pixels = new byte[width * height * PixelBytes];
        for (var offset = 0; offset < pixels.Length; offset += PixelBytes)
        {
            pixels[offset] = blue;
            pixels[offset + GreenOffset] = green;
            pixels[offset + RedOffset] = red;
        }

        return pixels;
    }

    /// <summary>Makes bytes with no short repeat, so priming data that is missing or out of place shows in the result.</summary>
    /// <param name="count">The number of bytes.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Pattern(int count)
    {
        const int Multiplier = 31;
        const int Spread = 7;
        var bytes = new byte[count];
        for (var index = 0; index < count; index++)
        {
            bytes[index] = (byte)((index * Multiplier) ^ (index >> Spread));
        }

        return bytes;
    }

    /// <summary>Makes pixels whose bytes count up from a start, so a misplaced line or pixel shows.</summary>
    /// <param name="count">The number of bytes.</param>
    /// <param name="start">The first byte.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Ramp(int count, int start)
    {
        var bytes = new byte[count];
        for (var index = 0; index < count; index++)
        {
            bytes[index] = (byte)(start + index);
        }

        return bytes;
    }
}
