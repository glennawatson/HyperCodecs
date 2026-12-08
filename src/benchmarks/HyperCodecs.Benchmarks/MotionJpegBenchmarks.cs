// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures independent JPEG video packets decoded to reusable native planes.</summary>
public class MotionJpegBenchmarks
{
    /// <summary>The picture width, including a partial block at the right edge.</summary>
    private const int Width = 641;

    /// <summary>The picture height, including a partial block at the lower edge.</summary>
    private const int Height = 481;

    /// <summary>The number of channels in the encoder input.</summary>
    private const int Channels = 3;

    /// <summary>The JPEG quality for the generated input.</summary>
    private const int Quality = 88;

    /// <summary>The coded frame, filled once.</summary>
    private readonly MediaPacket _packet = new();

    /// <summary>Receives the frame until it is recycled.</summary>
    private readonly List<VideoFrame> _frames = [with(1)];

    /// <summary>The managed decoder for the coded track.</summary>
    private VideoDecoder? _decoder;

    /// <summary>Gets or sets the frame's source subsampling.</summary>
    [Params(JpegChromaSubsampling.Yuv420, JpegChromaSubsampling.Yuv422, JpegChromaSubsampling.Yuv444)]
    public JpegChromaSubsampling Sampling { get; set; }

    /// <summary>Generates the JPEG frame outside the measured region and prepares recyclable output.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var pixels = new byte[Width * Height * Channels];
        new SeededRandom(Width).NextBytes(pixels);
        var output = new ArrayBufferWriter<byte>();
        JpegEncoder.EncodeRedGreenBlue24(pixels, new(Width, Height), Quality, Sampling, output, CancellationToken.None);
        output.WrittenSpan.CopyTo(_packet.Begin(0, output.WrittenCount, 0, 0, true));
        _decoder = VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.MotionJpeg, 0, 0, 0, Width, Height, default));
        _ = Decode();
    }

    /// <summary>Reconstructs a coded frame and hands its sample planes back to the decoder.</summary>
    /// <returns>The number of decoded luma and chroma samples.</returns>
    [Benchmark]
    public int Decode()
    {
        var decoder = Required.Value(_decoder);
        decoder.Decode(_packet, _frames);
        var frame = _frames[0];
        var samples = frame.Y.Length + frame.U.Length + frame.V.Length;
        _frames.Clear();
        decoder.Recycle(frame);
        return samples;
    }

    /// <summary>Releases the decoder after the measurements.</summary>
    [GlobalCleanup]
    public void Cleanup() => _decoder?.Dispose();
}
