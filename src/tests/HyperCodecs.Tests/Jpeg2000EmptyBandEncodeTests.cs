// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks lossy encoding of images so narrow that some subbands are empty.</summary>
public sealed class Jpeg2000EmptyBandEncodeTests
{
    /// <summary>Encodes and decodes a one-sample-wide or one-sample-tall lossy image.</summary>
    /// <param name="width">The image width.</param>
    /// <param name="height">The image height.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, 1)]
    [Arguments(1, 0x5)]
    [Arguments(0x5, 1)]
    public async Task EncodePackedCodestream_LossyNarrowImage_RoundTripsWithinTolerance(int width, int height, CancellationToken token)
    {
        const int Levels = 2;
        const float Step = 0.5F;
        const int Tolerance = 0x8;
        const int Gray = 0x60;
        var size = new ImageSize(width, height);
        var options = new Jpeg2000EncodingOptions(Levels, new(Jpeg2000Encoder.TileSide, Jpeg2000Encoder.TileSide), default, 1, Step);
        var pixels = new byte[width * height];
        pixels.AsSpan().Fill(Gray);
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedCodestream(pixels, new(size, 1, Jpeg2000SamplePrecision.ByteBits), options, writer, token);
        var decoded = new int[width * height];

        _ = Jpeg2000Decoder.DecodePlanar(writer.WrittenSpan, decoded, token);

        var close = true;
        foreach (var value in decoded)
        {
            close &= Math.Abs(value - Gray) <= Tolerance;
        }

        await Assert.That(close).IsTrue();
    }
}
