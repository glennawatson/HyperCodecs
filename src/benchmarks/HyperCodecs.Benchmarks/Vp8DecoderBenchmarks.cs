// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Tests;
using HyperCodecs.Video.Vp8;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures warmed VP8 reconstruction of keyframes and reference-only interframes.</summary>
public class Vp8DecoderBenchmarks
{
    /// <summary>A coded width with partial macroblocks.</summary>
    private const int PreviewWidth = 513;

    /// <summary>A common high-definition coded width.</summary>
    private const int HighDefinitionWidth = 1280;

    /// <summary>The numerator of the height-to-width ratio.</summary>
    private const int HeightNumerator = 9;

    /// <summary>The denominator of the height-to-width ratio.</summary>
    private const int HeightDenominator = 16;

    /// <summary>Receives the one shown frame before recycling.</summary>
    private readonly List<VideoFrame> _frames = [];

    /// <summary>The warmed decoder with its reference state.</summary>
    private Vp8Decoder? _decoder;

    /// <summary>A texture-rich keyframe.</summary>
    private MediaPacket _key = new();

    /// <summary>A shown interframe predicted entirely from the preceding frame.</summary>
    private MediaPacket _repeat = new();

    /// <summary>An interframe predicting fractionally from the unchanged golden reference.</summary>
    private MediaPacket _fractional = new();

    /// <summary>Gets or sets the coded width of the benchmark packets.</summary>
    [Params(PreviewWidth, HighDefinitionWidth)]
    public int Width { get; set; }

    /// <summary>Encodes deterministic packets and warms the decoder and output pool.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var height = (Width * HeightNumerator) / HeightDenominator;
        var track = Vp8DecoderFixtures.Track(Width, height);
        _key = Vp8DecoderFixtures.Key(Width, height, CancellationToken.None);
        _repeat = Vp8DecoderFixtures.Repeat(track, 1, show: true);
        _fractional = Vp8DecoderFixtures.Fractional(track);
        _decoder = Vp8Decoder.Create(track);
        _ = DecodeKeyFrame();
        _ = DecodeInterframe();
        _ = DecodeInterframe();
        _ = DecodeFractionalInterframe();
    }

    /// <summary>Disposes the warmed decoder.</summary>
    [GlobalCleanup]
    public void Cleanup() => _decoder?.Dispose();

    /// <summary>Decodes an intra-coded packet and returns its luma size.</summary>
    /// <returns>The number of reconstructed luma samples.</returns>
    [Benchmark]
    public int DecodeKeyFrame() => Decode(_key);

    /// <summary>Decodes a reference-only packet with zero motion.</summary>
    /// <returns>The number of reconstructed luma samples.</returns>
    [Benchmark]
    public int DecodeInterframe() => Decode(_repeat);

    /// <summary>Decodes a half-pixel interframe using the golden reference.</summary>
    /// <returns>The number of reconstructed luma samples.</returns>
    [Benchmark]
    public int DecodeFractionalInterframe() => Decode(_fractional);

    /// <summary>Reconstructs one packet using reusable caller and decoder storage.</summary>
    /// <param name="packet">The complete VP8 frame.</param>
    /// <returns>The number of reconstructed luma samples.</returns>
    private int Decode(MediaPacket packet)
    {
        var decoder = _decoder;
        ArgumentNullException.ThrowIfNull(decoder);
        decoder.Decode(packet, _frames);
        var frame = _frames[0];
        _frames.Clear();
        decoder.Recycle(frame);
        return frame.Y.Length;
    }
}
