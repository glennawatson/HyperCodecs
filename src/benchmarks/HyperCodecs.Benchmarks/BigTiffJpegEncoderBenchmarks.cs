// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures BigTIFF baseline JPEG writing with reusable in-memory streams.</summary>
public class BigTiffJpegEncoderBenchmarks
{
    /// <summary>The odd visible width.</summary>
    private const int Width = 769;

    /// <summary>The odd visible height.</summary>
    private const int Height = 513;

    /// <summary>The stored tile edge.</summary>
    private const int TileEdge = 64;

    /// <summary>The destination storage grown during setup.</summary>
    private readonly MemoryStream _output = new();

    /// <summary>The source stream positioned before every benchmark invocation.</summary>
    private MemoryStream _input = new();

    /// <summary>Gets or sets whether the input is grayscale.</summary>
    [Params(false, true)]
    public bool Gray { get; set; }

    /// <summary>Gets or sets whether to emit tiles instead of strips.</summary>
    [Params(false, true)]
    public bool Tiled { get; set; }

    /// <summary>Creates reproducible samples and warms the destination capacity.</summary>
    /// <returns>The initial write to the reusable output stream.</returns>
    [GlobalSetup]
    public async Task Setup()
    {
        const int Seed = 901;
        var count = Width * Height * (Gray ? 1 : ImageSize.PixelBytes);
        var pixels = new byte[count];
        new SeededRandom(Seed).NextBytes(pixels);
        _input.Dispose();
        _input = new(pixels, writable: false);
        _ = await Encode().ConfigureAwait(false);
    }

    /// <summary>Disposes the benchmark streams.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _input.Dispose();
        _output.Dispose();
    }

    /// <summary>Writes the selected profile, including its BigTIFF directory and index.</summary>
    /// <returns>The length of the encoded image.</returns>
    [Benchmark]
    public async ValueTask<long> Encode()
    {
        _input.Position = 0;
        _output.Position = 0;
        await WriteAsync(new(Width, Height)).ConfigureAwait(false);
        return _output.Position;
    }

    /// <summary>Selects the matching encoder for the benchmark parameters.</summary>
    /// <param name="size">The visible dimensions.</param>
    /// <returns>The encoding operation.</returns>
    private ValueTask WriteAsync(ImageSize size)
    {
        const int Quality = JpegEncoderTables.DefaultQuality;
        const JpegChromaSubsampling Sampling = JpegChromaSubsampling.Yuv420;
        if (Tiled)
        {
            var tile = new ImageSize(TileEdge, TileEdge);
            return Gray
                ? BigTiffEncoder.EncodeJpegGrayTilesAsync(_input, size, tile, _output, Quality, CancellationToken.None)
                : BigTiffEncoder.EncodeJpegTilesAsync(_input, size, tile, _output, Quality, Sampling, CancellationToken.None);
        }

        return Gray
            ? BigTiffEncoder.EncodeJpegGrayAsync(_input, size, _output, Quality, CancellationToken.None)
            : BigTiffEncoder.EncodeJpegAsync(_input, size, _output, Quality, Sampling, CancellationToken.None);
    }
}
