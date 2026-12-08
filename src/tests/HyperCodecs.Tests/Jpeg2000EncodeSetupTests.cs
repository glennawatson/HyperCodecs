// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks encoder file headers and quantization of images that have empty subbands.</summary>
public sealed class Jpeg2000EncodeSetupTests
{
    /// <summary>The sample value of every pixel.</summary>
    private const byte Level = 0x4D;

    /// <summary>Writes the JPH brand when the codestream uses high throughput coding.</summary>
    /// <param name="highThroughput">Whether the options select high throughput coding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task WriteFile_Brand_FollowsTheCodingMode(bool highThroughput)
    {
        var writer = new ArrayBufferWriter<byte>();

        Jpeg2000EncodeHeaders.WriteFile(writer, new(1, 1), Jpeg2000EncodingOptions.Default with { HighThroughput = highThroughput });

        await Assert.That(writer.WrittenSpan.IndexOf("jph "u8) >= 0).IsEqualTo(highThroughput);
    }

    /// <summary>Quantizes a tiny image whose upper decomposition levels have no coefficients.</summary>
    /// <param name="width">The image width.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(3)]
    public async Task EncodePackedCodestream_EmptySubbands_QuantizesWithoutError(int width, CancellationToken token)
    {
        const int Levels = 3;
        var size = new ImageSize(width, 1);
        var pixels = new byte[width];
        pixels.AsSpan().Fill(Level);
        var writer = new ArrayBufferWriter<byte>();
        var options = Jpeg2000EncodingOptions.Default with { DecompositionLevels = Levels, QuantizationStep = 1F };

        Jpeg2000Encoder.EncodePackedCodestream(pixels, new(size, 1, Jpeg2000SamplePrecision.ByteBits), options, writer, token);

        var decoded = new int[width];
        var information = Jpeg2000Decoder.DecodePlanar(writer.WrittenSpan, decoded, token);
        await Assert.That(information.Size).IsEqualTo(size);
    }
}
