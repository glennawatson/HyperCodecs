// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures reversible chroma-key encoding, packed decoding and native comparisons.</summary>
public class Jpeg2000ChromaKeyBenchmarks
{
    /// <summary>The number of pixels in the scanline.</summary>
    private const int Width = 4096;

    /// <summary>The native channel value of the transparent colour.</summary>
    private const ushort KeySample = 0x541A;

    /// <summary>The reused straight RGBA destination.</summary>
    private readonly byte[] _redGreenBlueAlpha = new byte[Width * ImageSize.PixelBytes];

    /// <summary>The output for repeated encoding.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>The interleaved unsigned native values for the encoder.</summary>
    private byte[] _packed = [];

    /// <summary>The reconstructed native values in channel order.</summary>
    private int[] _samples = [];

    /// <summary>The sampling descriptors for the native planes.</summary>
    private Jpeg2000ComponentPlane[] _planes = [];

    /// <summary>The encoded JPX source for decoding and metadata.</summary>
    private ReadOnlyMemory<byte> _image;

    /// <summary>The dimensions of the interleaved input.</summary>
    private Jpeg2000PackedLayout _layout;

    /// <summary>The decoded native row geometry.</summary>
    private Jpeg2000PlanarInformation _planar;

    /// <summary>The file options and the native key codes.</summary>
    private Jpeg2000FileOptions _file;

    /// <summary>Gets or sets the number of native grey or RGB channels.</summary>
    [Params(1, Jpeg2000Header.ColorComponents)]
    public int Channels { get; set; }

    /// <summary>Creates a 16-bit row with alternating keyed and independently varied pixels.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int RandomSeed = 6391;
        const int Alternate = 2;
        var row = new ImageSize(Width, 1);
        _layout = new(row, Channels, Jpeg2000SamplePrecision.WordBits);
        _packed = new byte[Width * Channels * sizeof(ushort)];
        new SeededRandom(RandomSeed).NextBytes(_packed);
        for (var pixel = 0; pixel < Width; pixel += Alternate)
        {
            var offset = pixel * Channels * sizeof(ushort);
            for (var channel = 0; channel < Channels; channel++)
            {
                BinaryPrimitives.WriteUInt16BigEndian(_packed.AsSpan(offset + (channel * sizeof(ushort))), KeySample);
            }
        }

        var key = new long[Channels];
        key.AsSpan().Fill(KeySample);
        _file = new() { ChromaKey = key };
        _image = EncodeSource();
        var token = CancellationToken.None;
        var metadata = Jpeg2000Decoder.GetFileMetadata(_image.Span, token);
        _planes = new Jpeg2000ComponentPlane[Channels];
        _planar = Jpeg2000Decoder.GetPlanarInformation(metadata.Codestream, _planes, token);
        _samples = new int[_planar.SampleCount];
        _ = Jpeg2000Decoder.DecodePlanar(metadata.Codestream, _samples, token);
    }

    /// <summary>Writes keyed JPX to reusable caller storage.</summary>
    /// <returns>The number of encoded bytes.</returns>
    [Benchmark]
    public int EncodeRaster()
    {
        _output.ResetWrittenCount();
        Jpeg2000Encoder.EncodePackedJpx(_packed, _layout, Jpeg2000EncodingOptions.Default, _file, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Decodes and applies the key through the public packed entry point.</summary>
    /// <returns>The image dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeRaster() => ImageDecoders.Decode(_image, _redGreenBlueAlpha, CancellationToken.None);

    /// <summary>Applies the key without entropy decoding, using the reusable native planes.</summary>
    [Benchmark]
    public void ApplyChromaKey()
    {
        const int Alpha = ImageSize.PixelBytes - 1;
        var token = CancellationToken.None;
        var metadata = Jpeg2000Decoder.GetFileMetadata(_image.Span, token);
        var rows = Jpeg2000SampleRows.Create(metadata, _planar, _planes, _samples, [], token);
        Jpeg2000RowWriter.WriteKey(rows, 0, _file.ChromaKey.Span, _redGreenBlueAlpha.AsSpan(Alpha), ImageSize.PixelBytes, token);
    }

    /// <summary>Encodes without reusing the benchmark's writable output.</summary>
    /// <returns>The readonly codestream used by the decode workload.</returns>
    private ReadOnlyMemory<byte> EncodeSource()
    {
        var output = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedJpx(_packed, _layout, Jpeg2000EncodingOptions.Default, _file, output, CancellationToken.None);
        return output.WrittenMemory;
    }
}
