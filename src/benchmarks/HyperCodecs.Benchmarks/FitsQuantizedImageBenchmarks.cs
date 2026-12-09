// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures quantized floating-point FITS images through their public entry points.</summary>
public class FitsQuantizedImageBenchmarks
{
    /// <summary>The raster width.</summary>
    private const int Width = 257;

    /// <summary>The raster height.</summary>
    private const int Height = 129;

    /// <summary>The reproducible dither seed.</summary>
    private const int Seed = 2431;

    /// <summary>The fixed grid step.</summary>
    private const double Step = 0.125;

    /// <summary>The image axes in FITS order.</summary>
    private static readonly int[] Axes = [Width, Height];

    /// <summary>The caller-owned output writer, reused on every encode.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>The generated input in native sample order.</summary>
    private readonly float[] _samples = new float[Width * Height];

    /// <summary>The caller-owned native output plane.</summary>
    private readonly float[] _native = new float[Width * Height];

    /// <summary>The caller-owned grayscale output.</summary>
    private readonly byte[] _redGreenBlueAlpha = new byte[Width * Height * ImageSize.PixelBytes];

    /// <summary>The compressed source produced before measurement.</summary>
    private byte[] _file = [];

    /// <summary>Gets or sets whether the integer grid uses subtractive noise.</summary>
    [Params(false, true)]
    public bool Dithered { get; set; }

    /// <summary>Builds a sample plane and warms the output writer outside measurements.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const float Rate = 0.023F;
        const float Amplitude = 90;
        const int BlankSpacing = 101;
        for (var index = 0; index < _samples.Length; index++)
        {
            _samples[index] = index % BlankSpacing == 0 ? float.NaN : MathF.Sin(index * Rate) * Amplitude;
        }

        _ = EncodeQuantizedTiles();
        _file = _output.WrittenSpan.ToArray();
    }

    /// <summary>Quantizes and writes the floating-point input as Rice tiles.</summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int EncodeQuantizedTiles()
    {
        _output.Clear();
        FitsImages.EncodeQuantizedSamples(_samples, Axes, FitsScaling.Identity, FitsTileCompression.Rice, new(Step, Dithered ? Seed : 0, false), _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Restores the original floating-point representation into native order.</summary>
    /// <returns>The reconstructed image metadata.</returns>
    [Benchmark]
    public FitsImageInformation ReadQuantizedTiles() => FitsImages.ReadRaw(_file, _native, CancellationToken.None);

    /// <summary>Renders the quantized image as a grayscale preview.</summary>
    /// <returns>The preview size.</returns>
    [Benchmark]
    public ImageSize RenderQuantizedTiles() => FitsImages.Decode(_file, _redGreenBlueAlpha, CancellationToken.None);
}
