// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Pict;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures compressed QuickDraw picture output with reused destination storage.</summary>
public class PictEncoderBenchmarks
{
    /// <summary>An odd image side, producing a scalar tail after full vector blocks.</summary>
    private const int Side = 257;

    /// <summary>The allowance for the file preamble, picture header and end opcode.</summary>
    private const int MetadataBytes = 1_024;

    /// <summary>The dimensions of the packed image.</summary>
    private static readonly ImageSize Size = new(Side, Side);

    /// <summary>The RGBA samples reused by all iterations.</summary>
    private readonly byte[] _pixels = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>The reusable encoded output.</summary>
    private readonly ArrayBufferWriter<byte> _output = new(Size.RedGreenBlueAlphaByteCount + MetadataBytes);

    /// <summary>Gets or sets whether the input exercises repeated rather than literal PackBits blocks.</summary>
    [Params(false, true)]
    public bool RepeatedColor { get; set; }

    /// <summary>Fills the input with either repeated or deterministic varying component samples.</summary>
    [GlobalSetup]
    public void Setup()
    {
        if (RepeatedColor)
        {
            _pixels.AsSpan().Fill(byte.MaxValue);
        }
        else
        {
            new SeededRandom(0).NextBytes(_pixels);
        }
    }

    /// <summary>Writes one complete extended version 2 file.</summary>
    /// <returns>The number of encoded bytes written.</returns>
    [Benchmark]
    public int Encode()
    {
        _output.ResetWrittenCount();
        PictEncoder.Encode(_pixels, Size, _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
