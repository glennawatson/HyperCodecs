// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures lossless FITS full-width tiles with a partial SIMD batch.</summary>
public class FitsTiledImageBenchmarks
{
    /// <summary>The logical sample width.</summary>
    private const int Width = 257;

    /// <summary>The logical sample height.</summary>
    private const int Height = 129;

    /// <summary>The measured native source plane.</summary>
    private readonly short[] _samples = new short[Width * Height];

    /// <summary>The native decoded plane.</summary>
    private readonly short[] _decoded = new short[Width * Height];

    /// <summary>The decoded preview bytes.</summary>
    private readonly byte[] _redGreenBlueAlpha = new byte[Width * Height * ImageSize.PixelBytes];

    /// <summary>The reusable destination writer.</summary>
    private readonly ArrayBufferWriter<byte> _writer = new();

    /// <summary>The stored reference file for the current parameter.</summary>
    private byte[] _file = [];

    /// <summary>Gets or sets the lossless tile codec.</summary>
    [Params(FitsTileCompression.Gzip, FitsTileCompression.ShuffledGzip, FitsTileCompression.Rice)]
    public FitsTileCompression Compression { get; set; }

    /// <summary>Builds a smooth sensor ramp with varying low bits and warms the output writer.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int DitherMask = 0xF;
        const int Step = 17;
        for (var index = 0; index < _samples.Length; index++)
        {
            _samples[index] = (short)((index / Width) + ((index % Width) * Step) + (index & DitherMask));
        }

        EncodeTiles();
        _file = _writer.WrittenSpan.ToArray();
    }

    /// <summary>Writes the selected tile format into a reusable buffer.</summary>
    [Benchmark]
    public void EncodeTiles()
    {
        _writer.ResetWrittenCount();
        FitsImages.EncodeTiledSamples(_samples, [Width, Height], FitsScaling.Identity, Compression, _writer, CancellationToken.None);
    }

    /// <summary>Reads the selected tile format into native samples.</summary>
    /// <returns>The logical image metadata.</returns>
    [Benchmark]
    public FitsImageInformation ReadNativeTiles() => FitsImages.ReadRaw(_file, _decoded, CancellationToken.None);

    /// <summary>Reads the selected gzip layout and computes a calibrated preview.</summary>
    /// <returns>The logical dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeTilePreview() => FitsImages.Decode(_file, _redGreenBlueAlpha, CancellationToken.None);
}
