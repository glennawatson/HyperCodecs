// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Mjpeg;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures QuickTime field packaging and decoding through recyclable video planes.</summary>
public class QuickTimeMotionJpegBenchmarks
{
    /// <summary>The picture width, including a partial horizontal block.</summary>
    private const int Width = 641;

    /// <summary>The picture height, with one fewer row in the bottom field.</summary>
    private const int Height = 481;

    /// <summary>The number of fields in an interlaced picture.</summary>
    private const int FieldCount = MotionJpegFieldCoding.MaximumFields;

    /// <summary>The source RGB channel count.</summary>
    private const int Channels = 3;

    /// <summary>The quality of the baseline JPEG fields.</summary>
    private const int Quality = 88;

    /// <summary>The top encoded field, prepared outside measurement.</summary>
    private readonly ArrayBufferWriter<byte> _top = new();

    /// <summary>The bottom encoded field, prepared outside measurement.</summary>
    private readonly ArrayBufferWriter<byte> _bottom = new();

    /// <summary>The reusable storage for encoded QuickTime samples.</summary>
    private readonly ArrayBufferWriter<byte> _sample = new();

    /// <summary>The coded frame, prepared outside measurement.</summary>
    private readonly MediaPacket _packet = new();

    /// <summary>Receives each frame temporarily before recycling.</summary>
    private readonly List<VideoFrame> _frames = [with(1)];

    /// <summary>The video decoder configured for the current sample format.</summary>
    private VideoDecoder? _decoder;

    /// <summary>Gets or sets whether to measure Motion JPEG B rather than A.</summary>
    [Params(false, true)]
    public bool Markerless { get; set; }

    /// <summary>Prepares fields, sample and decoder before measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        EncodeField(_top, (Height + 1) / FieldCount);
        EncodeField(_bottom, Height / FieldCount);
        _ = Write();
        _sample.WrittenSpan.CopyTo(_packet.Begin(0, _sample.WrittenCount, 0, 0, true));
        var configuration = MotionJpegFieldCoding.CreateConfiguration([FieldCount, 1], Markerless, [], []);
        _decoder = VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.MotionJpeg, 0, 0, 0, Width, Height, configuration));
        _ = Decode();
    }

    /// <summary>Packages the two source JPEGs as one QuickTime sample.</summary>
    /// <returns>The encoded sample length.</returns>
    [Benchmark]
    public int Write()
    {
        _sample.ResetWrittenCount();
        if (Markerless)
        {
            QuickTimeMotionJpeg.WriteB(_top.WrittenSpan, _bottom.WrittenSpan, _sample, CancellationToken.None);
        }
        else
        {
            QuickTimeMotionJpeg.WriteA(_top.WrittenSpan, _bottom.WrittenSpan, _sample, CancellationToken.None);
        }

        return _sample.WrittenCount;
    }

    /// <summary>Reconstructs the interlaced picture and recycles its sample planes.</summary>
    /// <returns>The number of samples reconstructed.</returns>
    [Benchmark]
    public int Decode()
    {
        var decoder = Required.Value(_decoder);
        decoder.Decode(_packet, _frames);
        var frame = _frames[0];
        _frames.Clear();
        decoder.Recycle(frame);
        return frame.Y.Length + frame.U.Length + frame.V.Length;
    }

    /// <summary>Releases the decoder after measurement.</summary>
    [GlobalCleanup]
    public void Cleanup() => _decoder?.Dispose();

    /// <summary>Encodes a deterministic 4:2:0 source field.</summary>
    /// <param name="destination">Receives the baseline JPEG.</param>
    /// <param name="height">The number of rows in this field.</param>
    private static void EncodeField(ArrayBufferWriter<byte> destination, int height)
    {
        var pixels = new byte[Width * height * Channels];
        new SeededRandom(height).NextBytes(pixels);
        JpegEncoder.EncodeRedGreenBlue24(pixels, new(Width, height), Quality, JpegChromaSubsampling.Yuv420, destination, CancellationToken.None);
    }
}
