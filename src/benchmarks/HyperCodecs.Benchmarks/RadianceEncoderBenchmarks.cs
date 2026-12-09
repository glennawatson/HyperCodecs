// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Radiance;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures Radiance float and sRGB byte encoding into a reused output buffer.</summary>
public class RadianceEncoderBenchmarks
{
    /// <summary>The width that uses flat RGBE bytes.</summary>
    private const int FlatWidth = 7;

    /// <summary>A medium width using planar packets.</summary>
    private const int MediumWidth = 257;

    /// <summary>A large width using planar packets.</summary>
    private const int LargeWidth = 1_025;

    /// <summary>The number of rows in each benchmark image.</summary>
    private const int Height = 192;

    /// <summary>The number of float samples in one linear pixel.</summary>
    private const int Channels = 3;

    /// <summary>The capacity reserved for the image header and row markers.</summary>
    private const int MetadataCapacity = 2_048;

    /// <summary>The seed for the repeatable source rasters.</summary>
    private const int Seed = 0x52474245;

    /// <summary>The output buffer, reused across invocations.</summary>
    private ArrayBufferWriter<byte> _output = new();

    /// <summary>The source RGBA8 image.</summary>
    private byte[] _redGreenBlueAlpha = [];

    /// <summary>The source HDR RGB image.</summary>
    private float[] _linear = [];

    /// <summary>The dimensions of the prepared sources.</summary>
    private ImageSize _size;

    /// <summary>Gets or sets the width of the image.</summary>
    [Params(FlatWidth, MediumWidth, LargeWidth)]
    public int Width { get; set; }

    /// <summary>Prepares source data and reserves a reusable output buffer.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int MaximumExpansion = 2;
        _size = new(Width, Height);
        _redGreenBlueAlpha = new byte[_size.RedGreenBlueAlphaByteCount];
        _linear = new float[RadianceImages.GetSampleCount(_size)];
        new SeededRandom(Seed).NextBytes(_redGreenBlueAlpha);
        _output = new((_redGreenBlueAlpha.Length * MaximumExpansion) + MetadataCapacity);
        for (var pixel = 0; pixel < _redGreenBlueAlpha.Length / ImageSize.PixelBytes; pixel++)
        {
            for (var component = 0; component < Channels; component++)
            {
                _linear[(pixel * Channels) + component] = _redGreenBlueAlpha[(pixel * ImageSize.PixelBytes) + component];
            }
        }
    }

    /// <summary>Writes the linear HDR image.</summary>
    /// <returns>The length of the encoded image.</returns>
    [Benchmark]
    public int EncodeLinear()
    {
        _output.ResetWrittenCount();
        RadianceImages.Encode(_linear, _size, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Linearizes and writes the sRGB image without alpha.</summary>
    /// <returns>The length of the encoded image.</returns>
    [Benchmark]
    public int EncodeRedGreenBlueAlpha()
    {
        _output.ResetWrittenCount();
        RadianceEncoder.EncodeRedGreenBlueAlpha(_redGreenBlueAlpha, _size, _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
