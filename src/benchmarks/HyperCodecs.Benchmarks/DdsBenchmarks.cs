// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures DDS lossless and BC-family operations on a texture with partial edge blocks.</summary>
public class DdsBenchmarks
{
    /// <summary>The odd texture width.</summary>
    private const int Width = 257;

    /// <summary>The odd texture height.</summary>
    private const int Height = 193;

    /// <summary>The packed source pixels.</summary>
    private readonly byte[] _pixels = new byte[Width * Height * ImageSize.PixelBytes];

    /// <summary>The reusable RGBA decode destination.</summary>
    private readonly byte[] _decoded = new byte[Width * Height * ImageSize.PixelBytes];

    /// <summary>The reusable output writer.</summary>
    private readonly ArrayBufferWriter<byte> _writer = new();

    /// <summary>The reference DDS generated in setup for the current format.</summary>
    private byte[] _file = [];

    /// <summary>Gets or sets the on-disk texture format.</summary>
    [Params(
        DdsEncoding.RedGreenBlueAlpha32,
        DdsEncoding.BlueGreenRedAlpha32,
        DdsEncoding.RedGreenBlueAlpha32Dx10,
        DdsEncoding.Bc1,
        DdsEncoding.Bc2,
        DdsEncoding.Bc3,
        DdsEncoding.Bc4Unsigned,
        DdsEncoding.Bc4Signed,
        DdsEncoding.Bc5Unsigned,
        DdsEncoding.Bc5Signed)]
    public DdsEncoding Encoding { get; set; }

    /// <summary>Prepares the texture and grows the writer outside the measured operations.</summary>
    [GlobalSetup]
    public void Setup()
    {
        new SeededRandom(0).NextBytes(_pixels);
        DdsImages.Encode(_pixels, new(Width, Height), Encoding, _writer, CancellationToken.None);
        _file = _writer.WrittenSpan.ToArray();
    }

    /// <summary>Writes the selected DDS layout into a pre-grown destination.</summary>
    /// <returns>The number of DDS bytes written.</returns>
    [Benchmark]
    public int Encode()
    {
        _writer.ResetWrittenCount();
        DdsImages.Encode(_pixels, new(Width, Height), Encoding, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }

    /// <summary>Reads the selected DDS layout into the reusable RGBA buffer.</summary>
    /// <returns>The image dimensions.</returns>
    [Benchmark]
    public ImageSize Decode() => DdsImages.Decode(_file, _decoded, CancellationToken.None);
}
