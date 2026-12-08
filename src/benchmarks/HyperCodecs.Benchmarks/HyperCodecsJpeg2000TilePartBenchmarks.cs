// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures small, pooled and sparse JPEG 2000 tile-part layouts.</summary>
public class HyperCodecsJpeg2000TilePartBenchmarks
{
    /// <summary>The released grayscale codestream used as the code-block source.</summary>
    private const string Fixture = "image-jpeg2000.j2k";

    /// <summary>Uses a small interleaved tile grid.</summary>
    private const string Interleaved = "Interleaved";

    /// <summary>Uses enough tiles and extra parts to exercise both pooled index tables.</summary>
    private const string Pooled = "Pooled";

    /// <summary>Uses a large sparse grid of tiles with no coefficients.</summary>
    private const string EmptyTiles = "EmptyTiles";

    /// <summary>Uses interleaved tiles with different coding styles and quantization steps.</summary>
    private const string MixedDefaults = "MixedDefaults";

    /// <summary>The encoded input reused in all invocations.</summary>
    private byte[] _encoded = [];

    /// <summary>The caller's packed pixels reused between iterations.</summary>
    private byte[] _pixels = [];

    /// <summary>Gets or sets the encoded tile layout to measure.</summary>
    [Params(Interleaved, Pooled, EmptyTiles, MixedDefaults)]
    public string Layout { get; set; } = Interleaved;

    /// <summary>Builds the benchmark input and allocates the writable image canvas.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var original = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", Fixture));
        _encoded = BuildInput(original, Layout);
        _pixels = new byte[ImageDecoders.GetSize(_encoded, CancellationToken.None).RedGreenBlueAlphaByteCount];
    }

    /// <summary>Decodes an image whose tile-parts use the selected layout.</summary>
    /// <returns>The decoded dimensions.</returns>
    [Benchmark]
    public ImageSize Decode() => ImageDecoders.Decode(_encoded, _pixels, CancellationToken.None);

    /// <summary>Builds a selected tile layout from the original fixture.</summary>
    /// <param name="source">The authored grayscale fixture.</param>
    /// <param name="layout">The benchmark layout name.</param>
    /// <returns>The encoded image.</returns>
    private static byte[] BuildInput(byte[] source, string layout)
    {
        const int SmallSide = 2;
        const int PooledWidth = 9;
        const int PooledHeight = 8;
        const int EmptyWidth = 67;
        const int EmptyHeight = 39;
        return layout switch
        {
            Pooled => Jpeg2000TilePartInput.Build(source, new(PooledWidth, PooledHeight), Jpeg2000TilePartInput.Mode.MiddleEmpty, CancellationToken.None).Data,
            EmptyTiles => Jpeg2000TileInput.Build(source, new(EmptyWidth, EmptyHeight), wavelet: false, empty: true, CancellationToken.None).Data,
            MixedDefaults => Jpeg2000TileDefaultInput.Build(source, true, CancellationToken.None).Data,
            _ => Jpeg2000TilePartInput.Build(source, new(SmallSide, SmallSide), Jpeg2000TilePartInput.Mode.WholePackets, CancellationToken.None).Data,
        };
    }
}
