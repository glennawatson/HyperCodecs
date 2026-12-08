// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Webp;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures VP8 alpha reconstruction into an existing RGBA canvas.</summary>
public class WebpAlphaBenchmarks
{
    /// <summary>The large raster width and height.</summary>
    private const int Edge = 512;

    /// <summary>The raw vertical filter in the header's filter field.</summary>
    private const byte Vertical = 0x08;

    /// <summary>The raw gradient filter in the header's filter field.</summary>
    private const byte Gradient = 0x0C;

    /// <summary>The decoded canvas size.</summary>
    private static readonly ImageSize Size = new(Edge, Edge);

    /// <summary>The ALPH header and residuals.</summary>
    private readonly byte[] _payload = new byte[(Edge * Edge) + 1];

    /// <summary>The reusable output canvas.</summary>
    private readonly byte[] _output = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>Gets or sets the compression and filter header byte.</summary>
    [Params((byte)0, Vertical, Gradient)]
    public byte Header { get; set; }

    /// <summary>Prepares the residuals and filter header.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 0x22A19;
        new SeededRandom(Seed).NextBytes(_payload);
        _payload[0] = Header;
    }

    /// <summary>Reconstructs raw alpha directly in the caller's RGBA buffer.</summary>
    /// <returns>The final reconstructed alpha.</returns>
    [Benchmark]
    public byte DecodeRawAlpha()
    {
        WebpAlpha.Decode(_payload, Size, _output, CancellationToken.None);
        return _output[^1];
    }
}
