// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures packed JPX encoding with the reversible and irreversible component transforms.</summary>
public class Jpeg2000ColorTransformBenchmarks
{
    /// <summary>Measures a byte or big-endian word raster with four channels.</summary>
    private const int Components = 4;

    /// <summary>The reused encoded output.</summary>
    private readonly ArrayBufferWriter<byte> _destination = new();

    /// <summary>The source RGB and opacity samples.</summary>
    private byte[] _samples = [];

    /// <summary>The size, channel count and bits per channel.</summary>
    private Jpeg2000PackedLayout _layout;

    /// <summary>The requested tile, wavelet and colour transform.</summary>
    private Jpeg2000EncodingOptions _options;

    /// <summary>Gets or sets the unsigned sample precision.</summary>
    [Params(Jpeg2000SamplePrecision.ByteBits, Jpeg2000SamplePrecision.WordBits)]
    public int BitDepth { get; set; }

    /// <summary>Gets or sets whether to use 9/7 and ICT rather than 5/3 and RCT.</summary>
    [Params(false, true)]
    public bool Irreversible { get; set; }

    /// <summary>Builds correlated RGB with independent opacity and warms the writer.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 2897;
        const int Width = 103;
        const int Height = 79;
        const int Tile = 47;
        const int Levels = 2;
        const float Step = 0.5F;
        const int ColorSpread = 4;
        var maximum = (1 << BitDepth) - 1;
        var bytes = BitDepth == Jpeg2000SamplePrecision.ByteBits ? 1 : sizeof(ushort);
        _samples = new byte[Width * Height * Components * bytes];
        var random = new SeededRandom(Seed);
        for (var index = 0; index < _samples.Length; index += Components * bytes)
        {
            var intensity = random.Next(maximum + 1);
            for (var component = 0; component < Jpeg2000Header.ColorComponents; component++)
            {
                var accent = random.Next(maximum / ColorSpread) - (maximum / (ColorSpread + ColorSpread));
                var value = Math.Clamp(intensity + accent, 0, maximum);
                WriteSample(_samples.AsSpan(index + (component * bytes)), bytes, value);
            }

            WriteSample(_samples.AsSpan(index + (Jpeg2000Header.ColorComponents * bytes)), bytes, random.Next(maximum + 1));
        }

        _layout = new(new(Width, Height), Components, BitDepth);
        _options = new(Levels, new(Tile, Tile), default, 1, Irreversible ? Step : 0) { ColorTransform = true };
        _ = Encode();
    }

    /// <summary>Encodes the packed input into the reused writer.</summary>
    /// <returns>The number of emitted bytes.</returns>
    [Benchmark]
    public int Encode()
    {
        var wrapper = new Jpeg2000FileOptions(Jpeg2000ColorSpace.Srgb, Jpeg2000AlphaAssociation.Straight, default);
        _destination.ResetWrittenCount();
        Jpeg2000Encoder.EncodePackedJpx(_samples, _layout, _options, wrapper, _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }

    /// <summary>Writes one native unsigned sample into the interleaved source.</summary>
    /// <param name="destination">The remaining packed bytes.</param>
    /// <param name="bytes">The width of the sample in bytes.</param>
    /// <param name="value">The unsigned sample.</param>
    private static void WriteSample(Span<byte> destination, int bytes, int value)
    {
        if (bytes == 1)
        {
            destination[0] = (byte)value;
            return;
        }

        BinaryPrimitives.WriteUInt16BigEndian(destination, (ushort)value);
    }
}
