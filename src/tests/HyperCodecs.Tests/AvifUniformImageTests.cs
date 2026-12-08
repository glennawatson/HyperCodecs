// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Avif;

namespace HyperCodecs.Tests;

/// <summary>Checks that single-colour AVIF images survive at both ends of the gray range.</summary>
public sealed class AvifUniformImageTests
{
    /// <summary>The side of the test image.</summary>
    private const int Side = 8;

    /// <summary>Round trips an image filled with one gray level.</summary>
    /// <param name="gray">The gray level.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments((byte)0)]
    [Arguments((byte)0x80)]
    [Arguments(byte.MaxValue)]
    public async Task Encode_UniformGray_RoundTrips(byte gray, CancellationToken token)
    {
        ImageSize size = new(Side, Side);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        for (var offset = 0; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            pixels.AsSpan(offset, ImageSize.PixelBytes).Fill(gray);
            pixels[offset + ImageSize.PixelBytes - 1] = byte.MaxValue;
        }

        var writer = new ArrayBufferWriter<byte>();
        AvifEncoder.Encode(pixels, size, writer, token);
        var decoded = new byte[pixels.Length];
        _ = ImageDecoders.Decode(writer.WrittenMemory, decoded, token);
        await Assert.That(decoded.AsSpan().SequenceEqual(pixels)).IsTrue();
    }
}
