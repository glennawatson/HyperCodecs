// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Video.Vp8;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures standalone VP8 keyframe encoding with a reused forward writer.</summary>
public class Vp8EncoderBenchmarks
{
    /// <summary>A target width that includes partial macroblocks.</summary>
    private const int Thumbnail = 129;

    /// <summary>A medium target width that includes partial macroblocks.</summary>
    private const int Preview = 513;

    /// <summary>A high-definition benchmark width.</summary>
    private const int HighDefinitionWidth = 1280;

    /// <summary>The numerator of the target height to width ratio.</summary>
    private const int HeightNumerator = 9;

    /// <summary>The denominator of the target height to width ratio.</summary>
    private const int HeightDenominator = 16;

    /// <summary>A neutral chroma sample and flat luma sample.</summary>
    private const byte Neutral = 128;

    /// <summary>The low-amplitude noise used to exercise high-frequency coefficients.</summary>
    private const int NoiseMask = 7;

    /// <summary>The gradient drift per row.</summary>
    private const int Step = 3;

    /// <summary>The seed for picture detail.</summary>
    private const int PatternSeed = 311;

    /// <summary>The reused output storage for both workloads.</summary>
    private readonly ArrayBufferWriter<byte> _destination = new();

    /// <summary>The fixed flat-color picture.</summary>
    private VideoFrame _flat = new(1, 1, 0);

    /// <summary>A picture with gradients and luma texture.</summary>
    private VideoFrame _pattern = new(1, 1, 0);

    /// <summary>Gets or sets the picture width.</summary>
    [Params(Thumbnail, Preview, HighDefinitionWidth)]
    public int Width { get; set; }

    /// <summary>Generates caller-owned inputs and grows the reusable output buffer before measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var height = (Width * HeightNumerator) / HeightDenominator;
        _flat = new(Width, height, 0);
        _pattern = new(Width, height, 0);
        Array.Fill(_flat.Y, Neutral);
        Array.Fill(_flat.U, Neutral);
        Array.Fill(_flat.V, Neutral);
        FillPattern(_pattern);
        _ = EncodePattern();
    }

    /// <summary>Writes a flat picture with only edge prediction residues.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodeFlat() => Encode(_flat);

    /// <summary>Writes a picture with both DC and AC coefficients.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodePattern() => Encode(_pattern);

    /// <summary>Builds a deterministic gradient with luma detail and neutral chroma.</summary>
    /// <param name="frame">The frame to populate.</param>
    private static void FillPattern(VideoFrame frame)
    {
        new SeededRandom(PatternSeed).NextBytes(frame.Y);
        for (var y = 0; y < frame.Height; y++)
        {
            var row = frame.Y.AsSpan(y * frame.Width, frame.Width);
            for (var x = 0; x < row.Length; x++)
            {
                row[x] = (byte)((x + (y * Step) + (row[x] & NoiseMask)) & byte.MaxValue);
            }
        }

        Array.Fill(frame.U, Neutral);
        Array.Fill(frame.V, Neutral);
    }

    /// <summary>Encodes the complete frame without allocating a new output buffer.</summary>
    /// <param name="source">The 4:2:0 source picture.</param>
    /// <returns>The encoded byte count.</returns>
    private int Encode(VideoFrame source)
    {
        _destination.ResetWrittenCount();
        Vp8Encoder.EncodeKeyFrame(new(source.Y, source.U, source.V, source.Width, source.Height), _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }
}
