// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Video.Ffv1;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures one reusable FFV1 decoder and output frame.</summary>
public class Ffv1DecoderBenchmarks
{
    /// <summary>The luma width of the generated frames.</summary>
    private const int Width = 352;

    /// <summary>The luma height of the generated frames.</summary>
    private const int Height = 288;

    /// <summary>The luma sample count in the generated frames.</summary>
    private const int PlaneLength = Width * Height;

    /// <summary>The keyed packet to decode on each invocation.</summary>
    private readonly MediaPacket _packet = new();

    /// <summary>The reused destination list.</summary>
    private readonly List<VideoFrame> _frames = [];

    /// <summary>The decoder retaining its warmed models and output storage.</summary>
    private Ffv1Decoder? _decoder;

    /// <summary>Gets or sets whether to decode a YCbCr frame rather than gray.</summary>
    [Params(false, true)]
    public bool Chroma { get; set; }

    /// <summary>Prepares a packet and warms the decoder.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var path = Chroma ? Environment.GetEnvironmentVariable("HYPERCODECS_FFV1_BENCHMARK_MATROSKA") : null;
        _decoder = string.IsNullOrEmpty(path) ? CreateGenerated() : ReadMatroska(path);
        _ = DecodeFrame();
    }

    /// <summary>Disposes the packet decoder.</summary>
    [GlobalCleanup]
    public void Cleanup() => _decoder?.Dispose();

    /// <summary>Decodes and recycles a complete picture without growing storage.</summary>
    /// <returns>The number of luma samples.</returns>
    [Benchmark]
    public int DecodeFrame()
    {
        Required.Value(_decoder).Decode(_packet, _frames);
        var frame = _frames[0];
        _frames.Clear();
        _decoder.Recycle(frame);
        return frame.Y.Length;
    }

    /// <summary>Generates gradients with larger local changes at a sparse grid of locations.</summary>
    /// <param name="bias">An offset that distinguishes the chroma planes.</param>
    /// <returns>The image plane.</returns>
    private static byte[] MakePlane(int bias)
    {
        const int FrequencyMask = 0x07;
        const int BiasScale = 101;
        var samples = new byte[PlaneLength];
        for (var row = 0; row < Height; row++)
        {
            for (var column = 0; column < Width; column++)
            {
                var texture = ((row + column) & FrequencyMask) == 0 ? row * column : 0;
                samples[(row * Width) + column] = (byte)(row + column + texture + (bias * BiasScale));
            }
        }

        return samples;
    }

    /// <summary>Creates a deterministic packet using the native FFV1 writer.</summary>
    /// <returns>The decoder for the generated packet.</returns>
    /// <exception cref="InvalidDataException">The generated configuration cannot be decoded.</exception>
    private Ffv1Decoder CreateGenerated()
    {
        var format = new Ffv1Format(Width, Height, Chroma ? Ffv1PixelFormat.LumaChroma444 : Ffv1PixelFormat.Gray8);
        var bytes = new ArrayBufferWriter<byte>();
        Ffv1Encoder.WriteConfiguration(format, bytes, CancellationToken.None);
        var track = new MediaTrack(0, MediaTrackKind.Video, MediaCodec.Ffv1, 0, 0, 0, Width, Height, bytes.WrittenSpan.ToArray());
        bytes.ResetWrittenCount();
        var y = MakePlane(0);
        if (Chroma)
        {
            Ffv1Encoder.Encode(format, y, MakePlane(1), MakePlane(-1), bytes, CancellationToken.None);
        }
        else
        {
            Ffv1Encoder.Encode(format, y, bytes, CancellationToken.None);
        }

        bytes.WrittenSpan.CopyTo(_packet.Begin(track.Index, bytes.WrittenCount, 0, 0, true));
        return Ffv1Decoder.Create(track) ?? throw new InvalidDataException("The generated FFV1 configuration did not open.");
    }

    /// <summary>Uses the first packet of an optionally supplied independent FFV1 file.</summary>
    /// <param name="path">The Matroska file to open.</param>
    /// <returns>The decoder for its first packet.</returns>
    /// <exception cref="InvalidDataException">The file does not begin with an FFV1 keyframe.</exception>
    private Ffv1Decoder ReadMatroska(string path)
    {
        using var file = MediaContainers.Open(path) ?? throw new InvalidDataException("The FFV1 benchmark file did not open.");
        var track = file.Tracks[0];
        if (!file.ReadPacket(_packet) || !_packet.IsKey || track.Codec != MediaCodec.Ffv1 || _packet.Track != track.Index)
        {
            throw new InvalidDataException("The FFV1 benchmark file must begin with an FFV1 keyframe.");
        }

        return Ffv1Decoder.Create(track) ?? throw new InvalidDataException("The FFV1 benchmark track was not supported.");
    }
}
