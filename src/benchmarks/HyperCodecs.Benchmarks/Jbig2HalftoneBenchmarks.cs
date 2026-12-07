// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures reconstruction of rotating halftone patterns in a PDF's native packed image format.</summary>
public class Jbig2HalftoneBenchmarks
{
    /// <summary>The width of the output raster.</summary>
    private const int Width = 503;

    /// <summary>The height of the output raster.</summary>
    private const int Height = 331;

    /// <summary>The encoded page and its shared dictionary.</summary>
    private Jbig2HalftoneFixture _input;

    /// <summary>The reused output canvas.</summary>
    private byte[] _destination = [];

    /// <summary>Gets or sets whether the grayscale values and collective bitmap use arithmetic coding.</summary>
    [Params(false, true)]
    public bool Arithmetic { get; set; }

    /// <summary>Prepares the source bytes and the caller-owned output.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int PatternWidth = 9;
        const int PatternHeight = 7;
        const int Columns = 77;
        const int Rows = 55;
        const int Origin = -11 * Jbig2HalftoneInput.Scale;
        const int Horizontal = 7 * Jbig2HalftoneInput.Scale;
        const int Vertical = Jbig2HalftoneInput.Scale / 2;
        const int PatternCount = 16;
        var grid = new Jbig2HalftoneInputGrid(new(Columns, Rows), Origin, 0, Horizontal, Vertical);
        var shape = new Jbig2HalftoneInputOptions(new(Width, Height), new(PatternWidth, PatternHeight), grid, PatternCount, 0, Arithmetic, 0, Arithmetic, false, true);
        _input = Jbig2HalftoneInput.Build(shape, CancellationToken.None);
        _destination = new byte[BilevelBitmap.GetStride(Width) * Height];
    }

    /// <summary>Decodes the patterns and gray values and composes the packed page.</summary>
    /// <returns>The decoded raster dimensions.</returns>
    [Benchmark]
    public ImageSize Decode() => Jbig2Images.DecodeEmbeddedBilevel(_input.Page, _input.Globals, 1, _destination, CancellationToken.None);
}
