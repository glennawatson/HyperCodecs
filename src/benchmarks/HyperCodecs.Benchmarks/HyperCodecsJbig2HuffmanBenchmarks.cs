// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Decodes a synthetic embedded JBIG2 page with a Huffman dictionary and text strip.</summary>
public class HyperCodecsJbig2HuffmanBenchmarks
{
    /// <summary>The synthetic page width.</summary>
    private const int Width = 8;

    /// <summary>The synthetic page height.</summary>
    private const int Height = 2;

    /// <summary>The reusable opaque RGBA output.</summary>
    private readonly byte[] _output = new byte[Width * Height * ImageSize.PixelBytes];

    /// <summary>The embedded page, dictionary and text segments.</summary>
    private byte[] _source = [];

    /// <summary>Builds an original page with two diagonal symbols and no external fixture.</summary>
    [GlobalSetup]
    public void Setup() => _source = Convert.FromHexString(
        "000000013000010000001300000008000000020000000000000000010000"
        + "000000030001010000001100010000000200000002B3F00090600080"
        + "00000004062003010000002E0000000800000002000000000000000000"
        + "0011000000000002"
        + "010000000000000000000000000000000000"
        + "000D50");

    /// <summary>Decodes the dictionary and text and writes the synthetic page into the reused output.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodeHuffmanText()
    {
        _ = Jbig2Images.DecodeEmbedded(_source, 1, _output, CancellationToken.None);
        return _output[0];
    }
}
