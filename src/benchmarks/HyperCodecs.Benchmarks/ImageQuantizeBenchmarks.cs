// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures choosing a 256-colour palette for a 1080p frame and mapping the frame to it.</summary>
public class ImageQuantizeBenchmarks
{
    /// <summary>The frame size.</summary>
    private static readonly ImageSize Size = new(1920, 1080);

    /// <summary>The source pixels.</summary>
    private byte[] _source = [];

    /// <summary>The pixels mapped.</summary>
    private byte[] _pixels = [];

    /// <summary>A palette chosen for the source.</summary>
    private ImagePalette? _palette;

    /// <summary>Gets or sets how the error is spread.</summary>
    [Params(ImageDither.None, ImageDither.FloydSteinberg, ImageDither.Ordered)]
    public ImageDither Dither { get; set; }

    /// <summary>Gets or sets a value indicating whether the frame is smooth like a photograph rather than random noise, the worst case.</summary>
    [Params(true, false)]
    public bool Photo { get; set; }

    /// <summary>Prepares the frame and palette.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 1_447;
        _source = Photo ? BenchmarkPixels.Smooth(Size, Seed) : BenchmarkPixels.Premultiplied(Size, Seed);
        _pixels = new byte[_source.Length];
        _palette = ImageQuantize.CreatePalette(_source, ImageBufferLayout.Packed(Size), ImagePalette.MaximumCount, CancellationToken.None);
    }

    /// <summary>Chooses the palette.</summary>
    /// <returns>The palette size, so the work is observed.</returns>
    [Benchmark]
    public int CreatePalette() =>
        ImageQuantize.CreatePalette(_source, ImageBufferLayout.Packed(Size), ImagePalette.MaximumCount, CancellationToken.None).Count;

    /// <summary>Maps a copy of the source to the palette.</summary>
    /// <returns>A byte, so the work is observed.</returns>
    [Benchmark]
    public byte Remap()
    {
        _source.CopyTo(_pixels.AsSpan());
        ImageQuantize.Remap(_pixels, ImageBufferLayout.Packed(Size), _palette!, Dither, CancellationToken.None);
        return _pixels[0];
    }
}
