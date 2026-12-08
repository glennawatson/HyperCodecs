// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Wmf;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures WMF vector playback into a reused raster buffer.</summary>
public class WmfBenchmarks
{
    /// <summary>The output width in pixels.</summary>
    private const int Width = 640;

    /// <summary>The output height in pixels.</summary>
    private const int Height = 480;

    /// <summary>A standard metafile with a filled rectangle and an overlapping filled ellipse.</summary>
    private static readonly byte[] Artwork = Convert.FromHexString(
        "0100090000032A0000000100070000000000"
        + "050000000C0206000800"
        + "07000000FC0200002060A0000000"
        + "040000002D010000"
        + "070000001B040500070001000100"
        + "0700000018040600080000000300"
        + "030000000000");

    /// <summary>The reusable packed RGBA output.</summary>
    private readonly byte[] _pixels = new byte[new ImageSize(Width, Height).RedGreenBlueAlphaByteCount];

    /// <summary>Renders the shapes at a larger output size.</summary>
    /// <returns>The red sample from the middle row.</returns>
    [Benchmark]
    public byte RenderWmf()
    {
        WmfImage.RenderRedGreenBlueAlpha32(Artwork, Width, Height, _pixels, CancellationToken.None);
        return _pixels[_pixels.Length / sizeof(ushort)];
    }
}
