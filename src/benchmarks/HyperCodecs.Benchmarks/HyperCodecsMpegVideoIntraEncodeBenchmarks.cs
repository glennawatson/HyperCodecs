// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Video.MpegVideo;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures encoding a two-picture MPEG elementary stream.</summary>
public class HyperCodecsMpegVideoIntraEncodeBenchmarks
{
    /// <summary>The fixed initial quantizer code for this input.</summary>
    private const int Quantizer = 4;

    /// <summary>Receives the headers and coded pictures.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>The two source frames, prepared before measurement.</summary>
    private VideoFrame[] _frames = [];

    /// <summary>Gets or sets the encoded video standard.</summary>
    [Params(MediaCodec.Mpeg1Video, MediaCodec.Mpeg2Video)]
    public MediaCodec Codec { get; set; }

    /// <summary>Gets or sets the picture height.</summary>
    [Params(480, 1080)]
    public int Height { get; set; }

    /// <summary>Builds source planes with sample gradients and primes destination capacity.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int StandardHeight = 480;
        const int StandardWidth = 640;
        const int HighWidth = 1920;
        const int LuminanceDifference = 51;
        var width = Height == StandardHeight ? StandardWidth : HighWidth;
        _frames = [CreateFrame(width, Height, 0, 0), CreateFrame(width, Height, 1, LuminanceDifference)];
        _ = EncodeSequence();
    }

    /// <summary>Writes the two-picture elementary stream into reused destination storage.</summary>
    /// <returns>The coded byte count, including sequence headers.</returns>
    [Benchmark]
    public int EncodeSequence()
    {
        _output.ResetWrittenCount();
        MpegVideoIntraEncoder.Encode(_frames, new(Codec, MpegVideoFrameRate.FramesPerSecond25, Quantizer), _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Builds one source picture with a gradient and discontinuities across the transform grid.</summary>
    /// <param name="width">The source width.</param>
    /// <param name="height">The source height.</param>
    /// <param name="time">The presentation time in seconds.</param>
    /// <param name="brightnessOffset">The offset applied to the luminance gradient.</param>
    /// <returns>The native eight-bit 4:2:0 frame.</returns>
    private static VideoFrame CreateFrame(int width, int height, double time, int brightnessOffset)
    {
        const int BlackLevel = 16;
        const int LuminanceRange = 220;
        const int HorizontalSlope = 3;
        const int VerticalSlope = 5;
        const byte BlueDifference = 114;
        const byte RedDifference = 156;
        var frame = new VideoFrame(width, height, time);
        for (var row = 0; row < height; row++)
        {
            for (var column = 0; column < width; column++)
            {
                var sample = ((column * HorizontalSlope) + (row * VerticalSlope) + brightnessOffset) % LuminanceRange;
                frame.Y[(row * width) + column] = (byte)(sample + BlackLevel);
            }
        }

        frame.U.AsSpan().Fill(BlueDifference);
        frame.V.AsSpan().Fill(RedDifference);
        return frame;
    }
}
