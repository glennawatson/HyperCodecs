// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures restoring mixed region and background coefficients in a JPEG 2000 tile.</summary>
public class HyperCodecsJpeg2000RegionBenchmarks
{
    /// <summary>The length of a tile's side.</summary>
    private const int Side = 64;

    /// <summary>The ROI magnitude shift in the generated codeword.</summary>
    private const byte Shift = 4;

    /// <summary>The generated tile dimensions.</summary>
    private static readonly ImageSize Size = new(Side, Side);

    /// <summary>The output reused across calls.</summary>
    private readonly byte[] _pixels = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>The encoded input constructed before measurement.</summary>
    private byte[] _source = [];

    /// <summary>Gets or sets whether the codeword is introduced across two quality layers.</summary>
    [Params(false, true)]
    public bool Layered { get; set; }

    /// <summary>Builds the deterministic input outside the timed operation.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const byte Region = 160;
        const byte Background = 123;
        const int PatternMask = 0xF;
        var values = new byte[Side * Side];
        for (var y = 0; y < Side; y++)
        {
            for (var x = 0; x < Side; x++)
            {
                values[(y * Side) + x] = ((y + x) & PatternMask) < (PatternMask / sizeof(ushort)) ? Region : Background;
            }
        }

        _source = Jpeg2000RegionInput.Build(values, Size, Shift, Layered, CancellationToken.None);
    }

    /// <summary>Decodes the tile into an existing output raster.</summary>
    /// <returns>The raster size.</returns>
    [Benchmark]
    public ImageSize Decode() => ImageDecoders.Decode(_source, _pixels, CancellationToken.None);
}
