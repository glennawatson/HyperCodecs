// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures HCOMPRESS on smooth and noisy astronomical image tiles with odd edges.</summary>
public class FitsHCompressImageBenchmarks
{
    /// <summary>The tile width.</summary>
    private const int Width = 257;

    /// <summary>The image height.</summary>
    private const int Height = 129;

    /// <summary>The native input plane.</summary>
    private readonly short[] _samples = new short[Width * Height];

    /// <summary>The reusable decoded plane.</summary>
    private readonly short[] _decoded = new short[Width * Height];

    /// <summary>The reusable preview output.</summary>
    private readonly byte[] _redGreenBlueAlpha = new byte[Width * Height * ImageSize.PixelBytes];

    /// <summary>The reusable destination FITS writer.</summary>
    private readonly ArrayBufferWriter<byte> _writer = new();

    /// <summary>The file read by the decoding benchmarks.</summary>
    private byte[] _file = [];

    /// <summary>Gets or sets whether the samples contain independent sensor noise.</summary>
    [Params(false, true)]
    public bool Noisy { get; set; }

    /// <summary>Builds the plane for the current parameter and warms the writer.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Slope = 19;
        const int LeftShift = 13;
        const int RightShift = 17;
        const int FinalShift = 5;
        var noise = 0x831E_E41BU;
        for (var index = 0; index < _samples.Length; index++)
        {
            noise ^= noise << LeftShift;
            noise ^= noise >> RightShift;
            noise ^= noise << FinalShift;
            _samples[index] = Noisy ? (short)noise : (short)((index / Width) + ((index % Width) * Slope));
        }

        EncodeTiles();
        _file = _writer.WrittenSpan.ToArray();
    }

    /// <summary>Encodes the plane into a reusable FITS buffer.</summary>
    [Benchmark]
    public void EncodeTiles()
    {
        _writer.ResetWrittenCount();
        FitsImages.EncodeTiledSamples(_samples, [Width, Height], FitsScaling.Identity, FitsTileCompression.HCompress, _writer, CancellationToken.None);
    }

    /// <summary>Decodes the native image samples.</summary>
    /// <returns>The decoded image metadata.</returns>
    [Benchmark]
    public FitsImageInformation ReadNativeTiles() => FitsImages.ReadRaw(_file, _decoded, CancellationToken.None);

    /// <summary>Decodes and projects a red-green-blue-alpha preview.</summary>
    /// <returns>The preview geometry.</returns>
    [Benchmark]
    public ImageSize DecodeTilePreview() => FitsImages.Decode(_file, _redGreenBlueAlpha, CancellationToken.None);
}
