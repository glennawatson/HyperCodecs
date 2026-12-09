// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures encoding JBIG1 into a caller-owned buffer.</summary>
public class JbigEncoderBenchmarks
{
    /// <summary>The sample width, matching a standard fax-width image.</summary>
    private const int Width = 1728;

    /// <summary>The sample height, spanning multiple fax stripes.</summary>
    private const int Height = 1025;

    /// <summary>The number of rows in one run of repeated lines.</summary>
    private const int BandHeight = 8;

    /// <summary>The distance between successive black bands in a row.</summary>
    private const int Period = 31;

    /// <summary>The width of a black run inside each period.</summary>
    private const int Run = 13;

    /// <summary>The image geometry shared by both benchmarks.</summary>
    private static readonly ImageSize Size = new(Width, Height);

    /// <summary>The reused writer for encoded bytes.</summary>
    private readonly ArrayBufferWriter<byte> _destination = new();

    /// <summary>The packed RGBA8 input for the selected pattern.</summary>
    private byte[] _pixels = [];

    /// <summary>Gets or sets whether adjacent rows repeat.</summary>
    [Params(false, true)]
    public bool RepeatLines { get; set; }

    /// <summary>Prepares a binary image and grows the output buffer before measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _pixels = new byte[Size.RedGreenBlueAlphaByteCount];
        for (var row = 0; row < Height; row++)
        {
            var shift = RepeatLines ? row / BandHeight : row;
            for (var x = 0; x < Width; x++)
            {
                var offset = ((row * Width) + x) * ImageSize.PixelBytes;
                var pixel = _pixels.AsSpan(offset, ImageSize.PixelBytes);
                pixel.Fill((x + shift) % Period < Run ? (byte)0 : byte.MaxValue);
                pixel[^1] = byte.MaxValue;
            }
        }

        JbigEncoder.Encode(_pixels, Size, _destination, CancellationToken.None);
    }

    /// <summary>Encodes the prepared sample and returns its exact compressed size.</summary>
    /// <returns>The number of output bytes.</returns>
    [Benchmark]
    public int EncodeBilevel()
    {
        _destination.ResetWrittenCount();
        JbigEncoder.Encode(_pixels, Size, _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }
}
