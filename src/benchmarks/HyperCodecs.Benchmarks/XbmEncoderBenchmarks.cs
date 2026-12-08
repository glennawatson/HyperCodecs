// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Xbm;

namespace HyperCodecs.Benchmarks;

/// <summary>Writes X11 bitmaps with reused output storage.</summary>
public class XbmEncoderBenchmarks
{
    /// <summary>The scalar-only image edge.</summary>
    private const int SmallEdge = 3;

    /// <summary>A medium image with a partial final output byte.</summary>
    private const int MediumEdge = 257;

    /// <summary>A larger image with a partial final output byte.</summary>
    private const int LargeEdge = 1_025;

    /// <summary>The number of pixels in a packed byte.</summary>
    private const int BitsPerByte = 8;

    /// <summary>The largest output contribution per packed byte, including a possible line prefix.</summary>
    private const int MaximumTextBytesPerLiteral = 8;

    /// <summary>Output capacity reserved for the declarations and closing brace.</summary>
    private const int DeclarationCapacity = 256;

    /// <summary>The deterministic seed for the benchmark sources.</summary>
    private const int Seed = 0x58424D;

    /// <summary>A custom symbol and hotspot that use all five declarations.</summary>
    private static readonly XbmEncodeOptions Options = new("cursor_bitmap", 0, 0);

    /// <summary>The reusable file output.</summary>
    private ArrayBufferWriter<byte> _output = new();

    /// <summary>The packed RGBA8 source.</summary>
    private byte[] _pixels = [];

    /// <summary>The 1-bit source, one packed scanline at a time.</summary>
    private byte[] _packed = [];

    /// <summary>The dimensions for the active input.</summary>
    private ImageSize _size;

    /// <summary>Gets or sets the width and height of the square source.</summary>
    [Params(SmallEdge, MediumEdge, LargeEdge)]
    public int Edge { get; set; }

    /// <summary>Fills the inputs and reserves the complete encoded file capacity.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _size = new(Edge, Edge);
        _pixels = new byte[_size.RedGreenBlueAlphaByteCount];
        _packed = new byte[(((Edge - 1) / BitsPerByte) + 1) * Edge];
        var random = new SeededRandom(Seed);
        random.NextBytes(_pixels);
        random.NextBytes(_packed);
        _output = new((_packed.Length * MaximumTextBytesPerLiteral) + DeclarationCapacity);
    }

    /// <summary>Thresholds RGBA8 and writes the bitmap declarations.</summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int EncodeRedGreenBlueAlpha()
    {
        _output.ResetWrittenCount();
        XbmEncoder.Encode(_pixels, _size, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Writes the bitmap declarations directly from 1-bit rows.</summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int EncodePacked()
    {
        _output.ResetWrittenCount();
        XbmEncoder.EncodePacked(_packed, _size, Options, _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
