// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the depth limits of the high throughput block decoder on crafted quantization and region markers.</summary>
public sealed class Jpeg2000HighThroughputBlockTests
{
    /// <summary>The quantization exponent byte that needs more than 22 bit-planes.</summary>
    private const byte DeepExponent = 20 << 3;

    /// <summary>The region-of-interest shift that exceeds a 64-bit coefficient.</summary>
    private const byte DeepShift = 50;

    /// <summary>The RGN marker code.</summary>
    private const ushort RegionOfInterest = 0xFF5E;

    /// <summary>The image edge in pixels.</summary>
    private const int Side = 2;

    /// <summary>The sample value of every pixel.</summary>
    private const byte Level = 0x55;

    /// <summary>The offset of the QCD length, after the marker.</summary>
    private const int LengthOffset = 2;

    /// <summary>Rejects subbands that need more bit-planes than the 32-bit path holds.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_QuantizationNeedsDeeperCoefficients_Throws(CancellationToken token)
    {
        var stream = Encode(token);
        var qcd = stream.AsSpan().IndexOf<byte>([0xFF, 0x5C]);
        var end = qcd + LengthOffset + BinaryPrimitives.ReadUInt16BigEndian(stream.AsSpan(qcd + LengthOffset));
        stream.AsSpan(end - 1, 1).Fill(DeepExponent);

        await Assert.That(() => Jpeg2000Decoder.DecodePlanar(stream, new int[4], token)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects region shifts that leave more bit-planes than a 64-bit coefficient holds.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeWidePlanar_RegionShiftNeedsMoreThanSixtyFourBits_Throws(CancellationToken token)
    {
        var stream = Jpeg2000HeaderInput.AddMain(Encode(token), RegionOfInterest, 0, 0, DeepShift);

        await Assert.That(() => Jpeg2000Decoder.DecodeWidePlanar(stream, new long[4], token)).Throws<NotSupportedException>();
    }

    /// <summary>Encodes a two by two high throughput grayscale image without wavelet levels.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The codestream.</returns>
    private static byte[] Encode(CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        var options = Jpeg2000EncodingOptions.Default with { HighThroughput = true, DecompositionLevels = 0 };
        var samples = new byte[Side * Side];
        samples.AsSpan().Fill(Level);
        Jpeg2000Encoder.EncodePackedCodestream(samples, new(new(Side, Side), 1, Jpeg2000SamplePrecision.ByteBits), options, writer, token);
        return writer.WrittenSpan.ToArray();
    }
}
