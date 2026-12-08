// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Icc;
using HyperCodecs.Images.Jpeg2000;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures complete JPX decode and display conversion through an embedded CMYK profile.</summary>
public class Jpeg2000IccRasterBenchmarks
{
    /// <summary>The width of the native scanline.</summary>
    private const int Width = 4096;

    /// <summary>The destination reused by every operation.</summary>
    private readonly byte[] _redGreenBlueAlpha = new byte[Width * ImageSize.PixelBytes];

    /// <summary>The reconstructed device planes for the colour-only measurement.</summary>
    private readonly int[] _samples = new int[Width * IccDeviceSpace.InkChannels];

    /// <summary>The sample grid and precision of each decoded device plane.</summary>
    private readonly Jpeg2000ComponentPlane[] _planes = new Jpeg2000ComponentPlane[IccDeviceSpace.InkChannels];

    /// <summary>The encoded image with an embedded device profile.</summary>
    private ReadOnlyMemory<byte> _encoded;

    /// <summary>The profile bytes for the dedicated conversion workload.</summary>
    private byte[] _profile = [];

    /// <summary>The decoded dimensions and precision for the conversion workload.</summary>
    private Jpeg2000PlanarInformation _layout;

    /// <summary>Gets or sets whether to use an ICC v4 multi-stage lookup instead of a legacy lookup.</summary>
    [Params(false, true)]
    public bool StagedLookup { get; set; }

    /// <summary>Builds a dense unsigned 16-bit CMYK scanline and embeds the selected lookup type.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 8127;
        const int Channels = IccDeviceSpace.InkChannels;
        var source = new byte[Width * Channels * sizeof(ushort)];
        new SeededRandom(Seed).NextBytes(source);
        _profile = StagedLookup ? IccAToBTestInput.Create(wide: true, matrix: false, lab: false) : IccLookupTestInput.Create(wide: true, lab: false);
        var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.Automatic, Jpeg2000AlphaAssociation.None, _profile);
        var output = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedJpx(
            source,
            new(new(Width, 1), Channels, Jpeg2000SamplePrecision.WordBits),
            Jpeg2000EncodingOptions.Default,
            file,
            output,
            CancellationToken.None);
        _encoded = output.WrittenMemory;
        var metadata = Jpeg2000Decoder.GetFileMetadata(_encoded.Span, CancellationToken.None);
        _layout = Jpeg2000Decoder.GetPlanarInformation(metadata.Codestream, _planes, CancellationToken.None);
        _ = Jpeg2000Decoder.DecodePlanar(metadata.Codestream, _samples, CancellationToken.None);
    }

    /// <summary>Reconstructs the original CMYK samples and writes the profile-converted RGBA scanline.</summary>
    /// <returns>The decoded image size.</returns>
    [Benchmark]
    public ImageSize DecodeProfiledCyanMagentaYellowBlack() => ImageDecoders.Decode(_encoded, _redGreenBlueAlpha, CancellationToken.None);

    /// <summary>Measures the device-to-sRGB stage with the source planes available.</summary>
    [Benchmark]
    public void ConvertProfiledCyanMagentaYellowBlack()
    {
        var token = CancellationToken.None;
        var metadata = Jpeg2000Decoder.GetFileMetadata(_encoded.Span, token);
        var rows = Jpeg2000SampleRows.Create(metadata, _layout, _planes, _samples, [], token);
        var lookup = IccLookupTransform.Read(IccProfile.Read(_profile, token), token);
        const byte Yellow = IccDeviceSpace.InkChannels - 2;
        const byte Black = IccDeviceSpace.InkChannels - 1;
        Jpeg2000IccLookupRaster.Write(rows, Jp2Channels.Opaque(IccDeviceSpace.InkChannels), lookup, [0, 1, Yellow, Black], _redGreenBlueAlpha, token);
    }
}
