// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Tests;
using HyperCodecs.Video.Vp9;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures reconstruction and reference display using warmed VP9 picture storage.</summary>
public class Vp9DecoderBenchmarks
{
    /// <summary>The synthetic keyframe packet.</summary>
    private readonly MediaPacket _keyframe = new();

    /// <summary>The one-byte reference display packet.</summary>
    private readonly MediaPacket _reference = new();

    /// <summary>The reusable display list.</summary>
    private readonly List<VideoFrame> _frames = [with(1)];

    /// <summary>The warmed managed decoder.</summary>
    private Vp9Decoder? _decoder;

    /// <summary>Gets or sets the independently encoded keyframe to decode.</summary>
    [Params(nameof(Vp9DecoderFixtures.TiledRed), nameof(Vp9DecoderFixtures.Textured), nameof(Vp9DecoderFixtures.ProfileOne444))]
    public string Keyframe { get; set; } = nameof(Vp9DecoderFixtures.Textured);

    /// <summary>Prepares the keyframe payload and display request.</summary>
    /// <exception cref="InvalidOperationException">The selected fixture does not exist.</exception>
    [GlobalSetup]
    public void Setup()
    {
        const byte ShowExistingProfileZero = 0x88;
        const byte ShowExistingProfileOne = 0xA8;
        var key = Keyframe switch
        {
            nameof(Vp9DecoderFixtures.TiledRed) => Vp9DecoderFixtures.TiledRed,
            nameof(Vp9DecoderFixtures.Textured) => Vp9DecoderFixtures.Textured,
            nameof(Vp9DecoderFixtures.ProfileOne444) => Vp9DecoderFixtures.ProfileOne444,
            _ => throw new InvalidOperationException("Unknown VP9 keyframe fixture."),
        };
        var bytes = Convert.FromHexString(key);
        bytes.CopyTo(_keyframe.Begin(0, bytes.Length, 0, 0, true));
        _reference.Begin(0, 1, 0, 0, false)[0] = Keyframe == nameof(Vp9DecoderFixtures.ProfileOne444) ? ShowExistingProfileOne : ShowExistingProfileZero;
        var header = Vp9HeaderReader.Read(bytes);
        _decoder = Vp9Decoder.Create(new(0, MediaTrackKind.Video, MediaCodec.Vp9, 0, 0, 0, header.Width, header.Height, default));
        _ = DecodeKeyframe();
    }

    /// <summary>Releases the warmed decoder.</summary>
    [GlobalCleanup]
    public void Cleanup() => _decoder?.Dispose();

    /// <summary>Decodes and recycles a lossless picture.</summary>
    /// <returns>The number of decoded luma samples.</returns>
    [Benchmark]
    public int DecodeKeyframe() => DecodeRecycle(_keyframe);

    /// <summary>Copies and recycles the previous picture for display.</summary>
    /// <returns>The number of displayed luma samples.</returns>
    [Benchmark]
    public int DisplayReference() => DecodeRecycle(_reference);

    /// <summary>Decodes a packet using the retained display storage.</summary>
    /// <param name="packet">The packet to decode.</param>
    /// <returns>The number of displayed luma samples.</returns>
    private int DecodeRecycle(MediaPacket packet)
    {
        var decoder = Required.Value(_decoder);
        decoder.Decode(packet, _frames);
        var frame = _frames[0];
        _frames.Clear();
        decoder.Recycle(frame);
        return frame.Y.Length;
    }
}
