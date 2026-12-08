// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures raw DNG encoding with reused output for byte, packed and word samples.</summary>
public class HyperCodecsDngEncoderBenchmarks
{
    /// <summary>The odd width of the test image.</summary>
    private const int Width = 1_025;

    /// <summary>The number of rows in each test image.</summary>
    private const int Height = 769;

    /// <summary>The number of samples in one linear RGB pixel.</summary>
    private const int RedGreenBlueChannels = 3;

    /// <summary>The uncompressed precision in the byte benchmark.</summary>
    private const int ByteBits = 8;

    /// <summary>The uncompressed precision in the packed Bayer benchmark.</summary>
    private const int PackedBits = 12;

    /// <summary>The uncompressed precision in the linear RGB benchmark.</summary>
    private const int WordBits = 16;

    /// <summary>The stress-case model length, spanning more than two output chunks.</summary>
    private const int CameraModelLength = 16_385;

    /// <summary>The reusable output capacity, including room for the largest raw strip table.</summary>
    private const int Capacity = (Width * Height * RedGreenBlueChannels * sizeof(ushort)) + 8_192;

    /// <summary>The zero-allocation output owner after initial setup.</summary>
    private readonly ArrayBufferWriter<byte> _output = new(Capacity);

    /// <summary>The byte-aligned Bayer codes.</summary>
    private readonly ushort[] _byteSamples = CreateSamples(Width * Height, ByteBits);

    /// <summary>The packed Bayer codes.</summary>
    private readonly ushort[] _packedSamples = CreateSamples(Width * Height, PackedBits);

    /// <summary>The camera-native linear RGB codes.</summary>
    private readonly ushort[] _wordSamples = CreateSamples(Width * Height * RedGreenBlueChannels, WordBits);

    /// <summary>The byte storage parameters.</summary>
    private readonly DngRawEncodingOptions _byteOptions = CreateOptions(ByteBits);

    /// <summary>The packed storage parameters.</summary>
    private readonly DngRawEncodingOptions _packedOptions = CreateOptions(PackedBits);

    /// <summary>The 16-bit camera-native storage parameters.</summary>
    private readonly DngRawEncodingOptions _wordOptions = CreateOptions(WordBits);

    /// <summary>The metadata-dominated input for bounded ASCII writing.</summary>
    private readonly DngRawEncodingOptions _longModelOptions = CreateOptions(ByteBits) with { Size = new(1, 1), UniqueCameraModel = new('M', CameraModelLength) };

    /// <summary>Writes Bayer samples through the eight-bit narrowing path.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodeBayer8()
    {
        _output.ResetWrittenCount();
        DngImages.EncodeBayerRaw(_byteSamples, _byteOptions, DngBayerPattern.Rggb, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Writes 12-bit Bayer samples using packed rows.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodeBayer12()
    {
        _output.ResetWrittenCount();
        DngImages.EncodeBayerRaw(_packedSamples, _packedOptions, DngBayerPattern.Rggb, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Writes 16-bit camera RGB using the whole-word path.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodeLinearRedGreenBlue16()
    {
        _output.ResetWrittenCount();
        DngImages.EncodeLinearRawRedGreenBlue(_wordSamples, _wordOptions, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Validates and writes a long camera model without staging its ASCII bytes.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodeLongCameraModel()
    {
        _output.ResetWrittenCount();
        DngImages.EncodeBayerRaw([0], _longModelOptions, DngBayerPattern.Rggb, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Builds an image of repeating unsigned sensor values.</summary>
    /// <param name="count">The number of interleaved raw samples.</param>
    /// <param name="bits">The encoded bits per sample.</param>
    /// <returns>The benchmark input samples.</returns>
    private static ushort[] CreateSamples(int count, int bits)
    {
        var samples = new ushort[count];
        var mask = (1 << bits) - 1;
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = (ushort)(index & mask);
        }

        return samples;
    }

    /// <summary>Creates the synthetic camera metadata for one input precision.</summary>
    /// <param name="bits">The precision in bits.</param>
    /// <returns>The raw DNG writer settings.</returns>
    private static DngRawEncodingOptions CreateOptions(int bits)
    {
        DngSignedRational[] matrix = [new(1, 1), new(0, 1), new(0, 1), new(0, 1), new(1, 1), new(0, 1), new(0, 1), new(0, 1), new(1, 1)];
        return new(new(Width, Height), bits, "Benchmark DNG", matrix, DngCalibrationIlluminant.D65, 0, (ushort)((1 << bits) - 1), 1);
    }
}
