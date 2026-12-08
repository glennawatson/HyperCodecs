// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures native JPX decoding and conversion from e-sRGB and ROMM RGB.</summary>
public class Jpeg2000ExtendedRedGreenBlueBenchmarks
{
    /// <summary>The width of the 16-bit device scanline.</summary>
    private const int Width = 4096;

    /// <summary>The red, green and blue device channel count.</summary>
    private const int Colors = Jpeg2000Header.ColorComponents;

    /// <summary>The reused display destination.</summary>
    private readonly byte[] _destination = new byte[Width * ImageSize.PixelBytes];

    /// <summary>The device planes for the colour-only workload.</summary>
    private readonly int[] _samples = new int[Width * Colors];

    /// <summary>The sample grid of each device plane.</summary>
    private readonly Jpeg2000ComponentPlane[] _planes = new Jpeg2000ComponentPlane[Colors];

    /// <summary>The same image stored as a lossless JPX file.</summary>
    private ReadOnlyMemory<byte> _file;

    /// <summary>The dimensions and precision of the device planes.</summary>
    private Jpeg2000PlanarInformation _layout;

    /// <summary>Gets or sets the declared JPX Baseline colour space.</summary>
    [Params(Jpeg2000ColorSpace.ExtendedSrgb, Jpeg2000ColorSpace.RommRedGreenBlue)]
    public Jpeg2000ColorSpace ColorSpace { get; set; }

    /// <summary>Builds a deterministic unsigned 16-bit JPX image covering the code range.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 8421;
        var samples = new byte[_samples.Length * sizeof(ushort)];
        new SeededRandom(Seed).NextBytes(samples);
        var writer = new ArrayBufferWriter<byte>();
        var token = CancellationToken.None;
        Jpeg2000Encoder.EncodePackedJpx(samples, new(new(Width, 1), Colors, Jpeg2000SamplePrecision.WordBits), Jpeg2000EncodingOptions.Default, new(ColorSpace, default, default), writer, token);
        _file = writer.WrittenMemory;
        var metadata = Jpeg2000Decoder.GetFileMetadata(_file.Span, token);
        _layout = Jpeg2000Decoder.GetPlanarInformation(metadata.Codestream, _planes, token);
        _ = Jpeg2000Decoder.DecodePlanar(metadata.Codestream, _samples, token);
    }

    /// <summary>Decodes the source through the public packed-image entry point.</summary>
    /// <returns>The image dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeRaster() => ImageDecoders.Decode(_file, _destination, CancellationToken.None);

    /// <summary>Converts the existing device planes, excluding entropy decoding.</summary>
    [Benchmark]
    public void ConvertRaster()
    {
        var token = CancellationToken.None;
        var metadata = Jpeg2000Decoder.GetFileMetadata(_file.Span, token);
        var rows = Jpeg2000SampleRows.Create(metadata, _layout, _planes, _samples, [], token);
        Jpeg2000ExtendedRedGreenBlueRaster.Write(rows, Jp2Channels.Opaque(Colors) with { ColorSpace = ColorSpace }, _destination, token);
    }
}
