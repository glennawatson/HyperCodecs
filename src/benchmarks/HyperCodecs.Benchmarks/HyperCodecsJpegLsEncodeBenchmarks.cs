// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.JpegLs;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures lossless JPEG-LS encoding of gray or RGB pixels into reusable storage.</summary>
public class HyperCodecsJpegLsEncodeBenchmarks
{
    /// <summary>An odd width exercises full SIMD groups and their scalar remainder.</summary>
    private const int Width = 257;

    /// <summary>The number of rows in the source.</summary>
    private const int Height = 193;

    /// <summary>The offset of blue in one packed RGBA pixel.</summary>
    private const int Blue = 2;

    /// <summary>The offset of alpha in one packed RGBA pixel.</summary>
    private const int Alpha = 3;

    /// <summary>The number of low address bits omitted when making the flat gray blocks.</summary>
    private const int GrayStepShift = 6;

    /// <summary>The common dimensions of every input.</summary>
    private static readonly ImageSize Size = new(Width, Height);

    /// <summary>The source pixels reused on each invocation.</summary>
    private readonly byte[] _pixels = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>The output writer retaining its capacity between invocations.</summary>
    private readonly ArrayBufferWriter<byte> _writer = new();

    /// <summary>Gets or sets whether to encode a single gray component instead of RGB.</summary>
    [Params(false, true)]
    public bool Gray { get; set; }

    /// <summary>Prepares stable image data and reserves the output storage.</summary>
    [GlobalSetup]
    public void Setup()
    {
        new SeededRandom(0).NextBytes(_pixels);
        for (var offset = 0; offset < _pixels.Length; offset += ImageSize.PixelBytes)
        {
            _pixels[offset + Alpha] = byte.MaxValue;
            if (!Gray)
            {
                continue;
            }

            var value = (byte)((offset >> GrayStepShift) & byte.MaxValue);
            _pixels[offset] = value;
            _pixels[offset + 1] = value;
            _pixels[offset + Blue] = value;
        }

        JpegLsEncoder.Encode(_pixels, Size, _writer, CancellationToken.None);
    }

    /// <summary>Writes one complete compressed image.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodeJpegLs()
    {
        _writer.ResetWrittenCount();
        JpegLsEncoder.Encode(_pixels, Size, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }
}
