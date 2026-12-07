// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Decodes standalone JBIG2 images into a reused packed RGBA buffer.</summary>
public class HyperCodecsJbig2Benchmarks
{
    /// <summary>The width of both reference images.</summary>
    private const int Width = 54;

    /// <summary>The height of both reference images.</summary>
    private const int Height = 44;

    /// <summary>The reusable page output.</summary>
    private readonly byte[] _pixels = new byte[Width * Height * ImageSize.PixelBytes];

    /// <summary>The input file with an arithmetic-coded region.</summary>
    private byte[] _arithmetic = [];

    /// <summary>The input file with the same region coded with MMR.</summary>
    private byte[] _mmr = [];

    /// <summary>The input page with an arithmetic dictionary and repeated symbols.</summary>
    private byte[] _text = [];

    /// <summary>Loads the generic and text encodings of the synthetic page.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _arithmetic = ReadFixture("jbig2-synthetic-arithmetic.hex");
        _mmr = ReadFixture("jbig2-synthetic-mmr.hex");
        _text = ReadFixture("jbig2-synthetic-text.hex");
    }

    /// <summary>Decodes a generic region encoded with arithmetic coding and typical-line prediction.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodeArithmetic()
    {
        _ = ImageDecoders.Decode(_arithmetic, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Decodes a generic region encoded with Group 4 MMR.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodeMmr()
    {
        _ = ImageDecoders.Decode(_mmr, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Decodes a text page that draws repeated symbols from a global dictionary.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodeText()
    {
        _ = ImageDecoders.Decode(_text, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Reads page metadata without decoding any region.</summary>
    /// <returns>The dimensions of the encoded page.</returns>
    [Benchmark]
    public ImageSize ReadMetadata() => ImageDecoders.GetSize(_arithmetic, CancellationToken.None);

    /// <summary>Reads the fixture bytes from its textual hex representation.</summary>
    /// <param name="name">The file name in the fixture folder.</param>
    /// <returns>The bytes of the standalone file.</returns>
    private static byte[] ReadFixture(string name) =>
        Convert.FromHexString(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name)).Trim());
}
