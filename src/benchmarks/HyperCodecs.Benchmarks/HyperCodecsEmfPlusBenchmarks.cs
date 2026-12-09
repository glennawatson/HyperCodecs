// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Renders transformed and blended EMF+ shapes into a reusable output.</summary>
public class HyperCodecsEmfPlusBenchmarks
{
    /// <summary>The destination width.</summary>
    private const int Width = 640;

    /// <summary>The destination height.</summary>
    private const int Height = 512;

    /// <summary>The scaled viewport with the same aspect ratio as the fixture.</summary>
    private static readonly ImageSize Size = new(Width, Height);

    /// <summary>The reused packed RGBA8 output buffer.</summary>
    private readonly byte[] _pixels = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>The input EMF+ metafile.</summary>
    private byte[] _source = [];

    /// <summary>Loads the specification-derived metafile.</summary>
    [GlobalSetup]
    public void Setup() =>
        _source = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-emfplus-solid.emf"));

    /// <summary>Renders the metafile into the reusable viewport.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte RenderEmfPlus()
    {
        EmfPlusRenderer.Render(_source, Size, _pixels, CancellationToken.None);
        return _pixels[0];
    }
}
