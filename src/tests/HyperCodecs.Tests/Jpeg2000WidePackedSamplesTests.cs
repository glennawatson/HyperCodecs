// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Round trips packed samples that need four and five bytes each.</summary>
public sealed class Jpeg2000WidePackedSamplesTests
{
    /// <summary>Writes a wide planar JP2 file and reads its samples back.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeWidePlanarJp2_GraySamples_RoundTrips(CancellationToken token)
    {
        const int Width = 3;
        long[] values = [0, 0x80, byte.MaxValue];
        var size = new ImageSize(Width, 1);
        Jpeg2000ComponentPlane[] planes = [new(size, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false))];
        var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.Grayscale, Jpeg2000AlphaAssociation.None, default);
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodeWidePlanarJp2(values, size, planes, Jpeg2000EncodingOptions.Default, file, writer, token);
        var decoded = new long[Width];

        _ = Jpeg2000Decoder.DecodeWidePlanar(writer.WrittenSpan, decoded, token);

        await Assert.That(decoded.AsSpan().SequenceEqual(values)).IsTrue();
    }

    /// <summary>Decodes wide samples when a tile header carries its own region marker.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeWidePlanar_TileHeaderRegionMarker_RoundTrips(CancellationToken token)
    {
        const ushort RegionOfInterest = 0xFF5E;
        const int Bits = 36;
        const int Bytes = 5;
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedCodestream(new byte[Bytes], new(new(1, 1), 1, Bits), Jpeg2000EncodingOptions.Default, writer, token);
        var source = Jpeg2000HeaderInput.AddTile(writer.WrittenSpan.ToArray(), RegionOfInterest, 0, 0, 0);
        var decoded = new long[1];

        _ = Jpeg2000Decoder.DecodeWidePlanar(source, decoded, token);

        await Assert.That(decoded[0]).IsEqualTo(0);
    }

    /// <summary>Encodes and decodes big-endian samples of four and five bytes.</summary>
    /// <param name="bits">The sample precision.</param>
    /// <param name="bytes">The bytes per sample.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(32, 4)]
    [Arguments(36, 5)]
    public async Task EncodePackedCodestream_WideSamples_RoundTrips(int bits, int bytes, CancellationToken token)
    {
        const int Samples = 3;
        long[] values = [0, 1L << (bits - 1), (1L << bits) - 1];
        var packed = new byte[Samples * bytes];
        for (var index = 0; index < Samples; index++)
        {
            for (var part = 0; part < bytes; part++)
            {
                packed[(index * bytes) + part] = (byte)(values[index] >> ((bytes - 1 - part) * Jpeg2000SamplePrecision.ByteBits));
            }
        }

        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedCodestream(packed, new(new(Samples, 1), 1, bits), Jpeg2000EncodingOptions.Default, writer, token);
        var decoded = new long[Samples];

        _ = Jpeg2000Decoder.DecodeWidePlanar(writer.WrittenSpan, decoded, token);

        await Assert.That(decoded.AsSpan().SequenceEqual(values)).IsTrue();
    }
}
