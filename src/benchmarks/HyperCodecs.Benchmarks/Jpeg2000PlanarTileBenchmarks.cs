// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures native tile delivery without allocating an image-sized destination.</summary>
public class Jpeg2000PlanarTileBenchmarks
{
    /// <summary>The generated full-page grayscale codestream.</summary>
    private byte[] _page = [];

    /// <summary>The generated codestream with independent component grids.</summary>
    private byte[] _sampled = [];

    /// <summary>Builds both codestreams outside the measured operations.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int PageWidth = 768;
        const int PageHeight = 576;
        const int PageTile = 128;
        const int Width = 137;
        const int Height = 93;
        const int TileSide = 67;
        const int Half = 2;
        var pageSize = new ImageSize(PageWidth, PageHeight);
        var pixels = new int[PageWidth * PageHeight];
        pixels.AsSpan().Fill(Jpeg2000SubsampledInput.Midpoint);
        var writer = new ArrayBufferWriter<byte>();
        var options = Jpeg2000EncodingOptions.Default with { TileSize = new(PageTile, PageTile), DecompositionLevels = Half };
        Jpeg2000Encoder.EncodePlanarCodestream(pixels, pageSize, [new(pageSize, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false))], options, writer, CancellationToken.None);
        _page = writer.WrittenSpan.ToArray();

        var shape = new Jpeg2000SubsampledInputOptions(new(Width, Height), new(TileSide, TileSide), Half, Half, Jpeg2000Progression.PositionComponentResolutionLayer, true, true);
        _sampled = Jpeg2000SubsampledInput.Build(shape, [new(1, 1), new(Half, 1), new(1, Half)], CancellationToken.None);
    }

    /// <summary>Delivers the grayscale page without storing all its samples.</summary>
    /// <returns>The number of delivered samples.</returns>
    [Benchmark]
    public int DecodePageTiles() => CountSamples(_page);

    /// <summary>Delivers tiled, multilayered independently sampled components.</summary>
    /// <returns>The number of delivered samples.</returns>
    [Benchmark]
    public int DecodeSampledTiles() => CountSamples(_sampled);

    /// <summary>Consumes each tile without copying its sample buffer.</summary>
    /// <param name="source">The generated codestream.</param>
    /// <returns>The number of delivered samples.</returns>
    private static int CountSamples(ReadOnlySpan<byte> source)
    {
        var samples = 0;
        _ = Jpeg2000Decoder.DecodePlanarTiles(source, 0, CountTile, ref samples, CancellationToken.None);
        return samples;
    }

    /// <summary>Counts the samples delivered in the current tile.</summary>
    /// <param name="tile">The current tile.</param>
    /// <param name="samples">The running sample count.</param>
    /// <param name="token">Cancels consumption.</param>
    private static void CountTile(scoped Jpeg2000PlanarTile tile, scoped ref int samples, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        samples += tile.Samples.Length;
    }
}
