// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Qoi;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures QOI encoding for long runs, small RGB differences and rapidly changing alpha.</summary>
public class QoiEncoderBenchmarks
{
    /// <summary>The shared preview width, chosen to leave a non-vector-aligned row tail.</summary>
    private const int Width = 513;

    /// <summary>The shared preview height.</summary>
    private const int Height = 384;

    /// <summary>The space to reserve around the worst-case payload for framing and writer requests.</summary>
    private const int WriterAllowance = 8192;

    /// <summary>The blue channel offset in each pixel.</summary>
    private const int BlueOffset = 2;

    /// <summary>The alpha channel offset in each pixel.</summary>
    private const int AlphaOffset = ImageSize.PixelBytes - 1;

    /// <summary>The size of each benchmark image.</summary>
    private static readonly ImageSize Size = new(Width, Height);

    /// <summary>The output buffer reused across invocations.</summary>
    private readonly ArrayBufferWriter<byte> _writer = new();

    /// <summary>An image containing uninterrupted opaque black runs.</summary>
    private readonly byte[] _flat = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>A mostly smooth RGB gradient with opaque alpha.</summary>
    private readonly byte[] _redGreenBlue = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>An image whose alpha changes between adjacent pixels.</summary>
    private readonly byte[] _redGreenBlueAlpha = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>Prepares the samples and reserves a worst-case output buffer.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int MaximumChunkLength = ImageSize.PixelBytes + 1;
        const int GreenStep = 3;
        const int BlueStep = 5;
        for (var offset = 0; offset < _redGreenBlue.Length; offset += ImageSize.PixelBytes)
        {
            var pixel = offset / ImageSize.PixelBytes;
            var line = pixel / Width;
            var column = pixel % Width;
            _flat[offset + AlphaOffset] = byte.MaxValue;
            _redGreenBlue[offset] = unchecked((byte)column);
            _redGreenBlue[offset + 1] = unchecked((byte)(column + line));
            _redGreenBlue[offset + BlueOffset] = unchecked((byte)line);
            _redGreenBlue[offset + AlphaOffset] = byte.MaxValue;
            _redGreenBlueAlpha[offset] = unchecked((byte)pixel);
            _redGreenBlueAlpha[offset + 1] = unchecked((byte)((column * GreenStep) + line));
            _redGreenBlueAlpha[offset + BlueOffset] = unchecked((byte)(pixel * BlueStep));
            _redGreenBlueAlpha[offset + AlphaOffset] = unchecked((byte)(pixel + line));
        }

        _ = _writer.GetSpan((Width * Height * MaximumChunkLength) + WriterAllowance);
    }

    /// <summary>Writes the flat image with runs split at the format limit.</summary>
    /// <returns>The length of the QOI file.</returns>
    [Benchmark]
    public int EncodeRuns() => Encode(_flat);

    /// <summary>Writes the opaque image with changing RGB channels.</summary>
    /// <returns>The length of the QOI file.</returns>
    [Benchmark]
    public int EncodeRedGreenBlueGradient() => Encode(_redGreenBlue);

    /// <summary>Writes the image with rapidly changing alpha.</summary>
    /// <returns>The length of the QOI file.</returns>
    [Benchmark]
    public int EncodeChangingAlpha() => Encode(_redGreenBlueAlpha);

    /// <summary>Writes a sample into the reused buffer.</summary>
    /// <param name="pixels">The packed RGBA8 sample.</param>
    /// <returns>The encoded byte count.</returns>
    private int Encode(ReadOnlySpan<byte> pixels)
    {
        _writer.ResetWrittenCount();
        QoiEncoder.Encode(pixels, Size, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }
}
