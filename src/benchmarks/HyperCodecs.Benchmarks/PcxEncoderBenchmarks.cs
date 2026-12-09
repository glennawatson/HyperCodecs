// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Pcx;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures managed PCX writing for both uniform and literal-heavy images.</summary>
public class PcxEncoderBenchmarks
{
    /// <summary>The width of a small thumbnail.</summary>
    private const int ThumbnailWidth = 32;

    /// <summary>The width of a preview whose planes need byte padding.</summary>
    private const int PreviewWidth = 257;

    /// <summary>The width of the full-size benchmark.</summary>
    private const int FullWidth = 1_920;

    /// <summary>The ratio of input width to height.</summary>
    private const int AspectRatio = 2;

    /// <summary>The repeatable random seed for literal-heavy input.</summary>
    private const int NoiseSeed = 0x504358;

    /// <summary>The maximum number of encoded bytes per uncompressed sample.</summary>
    private const int RunBytes = 2;

    /// <summary>The reused output buffer.</summary>
    private readonly ArrayBufferWriter<byte> _writer = new();

    /// <summary>The dimensions for the current parameters.</summary>
    private ImageSize _size;

    /// <summary>The reused packed RGBA8 input.</summary>
    private byte[] _pixels = [];

    /// <summary>Gets or sets the width of the input image.</summary>
    [Params(ThumbnailWidth, PreviewWidth, FullWidth)]
    public int Width { get; set; }

    /// <summary>Gets or sets a value indicating whether the input uses random samples rather than one colour.</summary>
    [Params(false, true)]
    public bool Noise { get; set; }

    /// <summary>Allocates the image and reserves the worst-case encoded output capacity.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _size = new(Width, Width / AspectRatio);
        _pixels = new byte[_size.RedGreenBlueAlphaByteCount];
        if (Noise)
        {
            new SeededRandom(NoiseSeed).NextBytes(_pixels);
        }

        _ = _writer.GetSpan(PcxHeader.Length + ((Width + (Width & 1)) * _size.Height * PcxHeader.RedGreenBluePlanes * RunBytes));
    }

    /// <summary>Writes one planar PCX to the reusable buffer.</summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int Encode()
    {
        _writer.ResetWrittenCount();
        PcxEncoder.Encode(_pixels, _size, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }
}
