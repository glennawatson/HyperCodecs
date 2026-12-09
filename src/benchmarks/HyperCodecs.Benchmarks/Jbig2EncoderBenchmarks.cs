// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Benchmarks;

/// <summary>Encodes synthetic bilevel documents from straight RGBA8 at three page sizes.</summary>
public class Jbig2EncoderBenchmarks
{
    /// <summary>The small page edge in pixels.</summary>
    private const int SmallEdge = 127;

    /// <summary>The medium page edge in pixels.</summary>
    private const int MediumEdge = 512;

    /// <summary>The large page edge in pixels.</summary>
    private const int LargeEdge = 1_729;

    /// <summary>The height of each alternating block of rows.</summary>
    private const int BandHeight = 8;

    /// <summary>The ratio of the page width to the width of a black run.</summary>
    private const int RunWidthDivisor = 4;

    /// <summary>The reusable output writer.</summary>
    private readonly ArrayBufferWriter<byte> _destination = new();

    /// <summary>The synthetic document's top-down color samples.</summary>
    private byte[] _pixels = [];

    /// <summary>The dimensions of the selected document.</summary>
    private ImageSize _size;

    /// <summary>Gets or sets the square page edge in pixels.</summary>
    [Params(SmallEdge, MediumEdge, LargeEdge)]
    public int Edge { get; set; }

    /// <summary>Paints staggered black bands and grows the destination outside the measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _size = new(Edge, Edge);
        _pixels = new byte[_size.RedGreenBlueAlphaByteCount];
        _pixels.AsSpan().Fill(byte.MaxValue);
        var width = Edge / RunWidthDivisor;
        var runBytes = width * ImageSize.PixelBytes;
        for (var row = 0; row < Edge; row++)
        {
            var inset = (row / BandHeight) % RunWidthDivisor * width;
            var offset = ((row * Edge) + inset) * ImageSize.PixelBytes;
            PaintBlack(_pixels.AsSpan(offset, runBytes));
        }

        Jbig2Encoder.Encode(_pixels, _size, _destination, CancellationToken.None);
    }

    /// <summary>Encodes one standalone page into a caller-owned buffer.</summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int Encode()
    {
        _destination.ResetWrittenCount();
        Jbig2Encoder.Encode(_pixels, _size, _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }

    /// <summary>Replaces a run of opaque white pixels with opaque black.</summary>
    /// <param name="pixels">The run's RGBA8 bytes.</param>
    private static void PaintBlack(Span<byte> pixels)
    {
        const int colorBytes = ImageSize.PixelBytes - 1;
        for (var offset = 0; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            pixels.Slice(offset, colorBytes).Clear();
        }
    }
}
