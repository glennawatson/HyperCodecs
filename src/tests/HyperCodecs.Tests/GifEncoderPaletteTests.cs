// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Gif;

namespace HyperCodecs.Tests;

/// <summary>Checks that the GIF encoder indexes runs of equal pixels.</summary>
public sealed class GifEncoderPaletteTests
{
    /// <summary>The number of equal pixels at the start of the test row.</summary>
    private const int RunPixels = 6;

    /// <summary>The number of pixels in the test row.</summary>
    private const int Width = 12;

    /// <summary>Indexes runs of equal pixels and single pixels in one row.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_RunsOfEqualPixels_RoundTrips(CancellationToken cancellationToken)
    {
        var pixels = new byte[Width * ImageSize.PixelBytes];
        for (var index = 0; index < Width; index++)
        {
            pixels[index * ImageSize.PixelBytes] = index < RunPixels ? (byte)0x20 : (byte)(0x40 + index);
            pixels[(index * ImageSize.PixelBytes) + 1] = 0x30;
            pixels[(index * ImageSize.PixelBytes) + 0x02] = 0x50;
            pixels[(index * ImageSize.PixelBytes) + 0x03] = byte.MaxValue;
        }

        var size = new ImageSize(Width, 1);
        var output = new ArrayBufferWriter<byte>();
        GifEncoder.Encode(pixels, size, output, cancellationToken);
        var decoded = new byte[pixels.Length];
        await Assert.That(GifImage.Decode(output.WrittenMemory, decoded, cancellationToken)).IsEqualTo(size);
        await Assert.That(decoded.AsSpan().SequenceEqual(pixels)).IsTrue();
    }
}
