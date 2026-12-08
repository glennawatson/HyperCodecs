// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.H265;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures a complete HEVC PCM picture with sparse or dense emulation prevention.</summary>
public class H265PcmEncoderBenchmarks
{
    /// <summary>The neutral chroma sample.</summary>
    private const byte Neutral = 128;

    /// <summary>The lowest studio-range luma value.</summary>
    private const int LumaMinimum = 16;

    /// <summary>The number of different studio-range luma values.</summary>
    private const int LumaLevels = 220;

    /// <summary>The numerator of the picture's aspect ratio.</summary>
    private const int AspectWidth = 16;

    /// <summary>The denominator of the picture's aspect ratio.</summary>
    private const int AspectHeight = 9;

    /// <summary>The reused destination, grown before measurement.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>The prepared input planes.</summary>
    private VideoFrame _frame = new(0, 0, 0);

    /// <summary>Gets or sets the visible width in samples.</summary>
    [Params(256, 1280, 1920)]
    public int Width { get; set; }

    /// <summary>Gets or sets a value indicating whether the source creates repeated zero pairs.</summary>
    [Params(false, true)]
    public bool EscapeHeavy { get; set; }

    /// <summary>Prepares and encodes one picture so the output capacity is ready for reuse.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _frame = new(Width, Width * AspectHeight / AspectWidth, 0);
        if (!EscapeHeavy)
        {
            for (var index = 0; index < _frame.Y.Length; index++)
            {
                _frame.Y[index] = (byte)(LumaMinimum + (index % LumaLevels));
            }

            _frame.U.AsSpan().Fill(Neutral);
            _frame.V.AsSpan().Fill(Neutral);
        }

        H265PcmEncoder.Encode(_frame, _output, CancellationToken.None);
    }

    /// <summary>Encodes the complete Annex B stream for the prepared picture.</summary>
    /// <returns>The length of the encoded stream.</returns>
    [Benchmark]
    public int Encode()
    {
        _output.ResetWrittenCount();
        H265PcmEncoder.Encode(_frame, _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
