// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures BC7 in DDS and both KTX containers with partial blocks on two edges.</summary>
public class Bc7TextureBenchmarks
{
    /// <summary>The logical texture width.</summary>
    private const int Width = 257;

    /// <summary>The logical texture height.</summary>
    private const int Height = 193;

    /// <summary>The reusable source texture.</summary>
    private readonly byte[] _pixels = new byte[Width * Height * ImageSize.PixelBytes];

    /// <summary>The reusable decode destination.</summary>
    private readonly byte[] _decoded = new byte[Width * Height * ImageSize.PixelBytes];

    /// <summary>The pre-grown encoded file writer.</summary>
    private readonly ArrayBufferWriter<byte> _writer = new();

    /// <summary>The encoded DDS workspace.</summary>
    private byte[] _dds = [];

    /// <summary>The encoded KTX 1 workspace.</summary>
    private byte[] _ktx1 = [];

    /// <summary>The encoded KTX 2 workspace.</summary>
    private byte[] _ktx2 = [];

    /// <summary>Builds the compressed textures and warms the writer outside measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        new SeededRandom(0).NextBytes(_pixels);
        EncodeDds();
        _dds = _writer.WrittenSpan.ToArray();
        EncodeKtx1();
        _ktx1 = _writer.WrittenSpan.ToArray();
        EncodeKtx2();
        _ktx2 = _writer.WrittenSpan.ToArray();
    }

    /// <summary>Encodes the texture as BC7 in a DX10 DDS.</summary>
    [Benchmark]
    public void EncodeDds()
    {
        _writer.ResetWrittenCount();
        DdsImages.Encode(_pixels, new(Width, Height), DdsEncoding.Bc7, _writer, CancellationToken.None);
    }

    /// <summary>Encodes the texture with the OpenGL BC7 format in KTX 1.</summary>
    [Benchmark]
    public void EncodeKtx1()
    {
        _writer.ResetWrittenCount();
        KtxImages.EncodeVersion1(_pixels, new(Width, Height), KtxTextureEncoding.Bc7, _writer, CancellationToken.None);
    }

    /// <summary>Encodes the texture with the Vulkan BC7 format in KTX 2.</summary>
    [Benchmark]
    public void EncodeKtx2()
    {
        _writer.ResetWrittenCount();
        KtxImages.EncodeVersion2(_pixels, new(Width, Height), KtxTextureEncoding.Bc7, _writer, CancellationToken.None);
    }

    /// <summary>Expands the BC7 DDS texture into a caller-owned buffer.</summary>
    /// <returns>The logical dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeDds() => DdsImages.Decode(_dds, _decoded, CancellationToken.None);

    /// <summary>Expands the BC7 KTX 1 texture into a caller-owned buffer.</summary>
    /// <returns>The logical dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeKtx1() => KtxImages.Decode(_ktx1, _decoded, CancellationToken.None);

    /// <summary>Expands the BC7 KTX 2 texture into a caller-owned buffer.</summary>
    /// <returns>The logical dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeKtx2() => KtxImages.Decode(_ktx2, _decoded, CancellationToken.None);
}
