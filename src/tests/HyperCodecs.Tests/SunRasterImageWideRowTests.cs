// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.SunRaster;

namespace HyperCodecs.Tests;

/// <summary>Checks byte-encoded Sun rasterfile rows too wide for the stack buffer.</summary>
public sealed class SunRasterImageWideRowTests
{
    /// <summary>The width in pixels, which exceeds the stack row buffer.</summary>
    private const int Width = 1100;

    /// <summary>The number of pixels in the four maximum-length runs.</summary>
    private const int LongRunPixels = 1024;

    /// <summary>Expands runs that fill a row larger than the stack buffer.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ByteEncodedWideRow_ExpandsRuns(CancellationToken cancellationToken)
    {
        byte[] runs = [0x80, 0xFF, 0x11, 0x80, 0xFF, 0x11, 0x80, 0xFF, 0x11, 0x80, 0xFF, 0x11, 0x80, 0x4B, 0x22];
        var source = new byte[SunRasterHeader.HeaderBytes + runs.Length];
        BinaryPrimitives.WriteUInt32BigEndian(source, 0x59A66A95);
        BinaryPrimitives.WriteInt32BigEndian(source.AsSpan(0x04), Width);
        BinaryPrimitives.WriteInt32BigEndian(source.AsSpan(0x08), 1);
        BinaryPrimitives.WriteInt32BigEndian(source.AsSpan(0x0C), SunRasterHeader.ByteDepth);
        BinaryPrimitives.WriteInt32BigEndian(source.AsSpan(0x10), runs.Length);
        BinaryPrimitives.WriteInt32BigEndian(source.AsSpan(0x14), 0x02);
        runs.CopyTo(source, SunRasterHeader.HeaderBytes);
        var pixels = new byte[new ImageSize(Width, 1).RedGreenBlueAlphaByteCount];

        await Assert.That(ImageDecoders.Decode(source, pixels, cancellationToken)).IsEqualTo(new(Width, 1));
        await Assert.That(pixels[0]).IsEqualTo((byte)0x11);
        await Assert.That(pixels[((LongRunPixels - 1) * ImageSize.PixelBytes) + 0x02]).IsEqualTo((byte)0x11);
        await Assert.That(pixels[LongRunPixels * ImageSize.PixelBytes]).IsEqualTo((byte)0x22);
        await Assert.That(pixels[^1]).IsEqualTo(byte.MaxValue);
    }
}
