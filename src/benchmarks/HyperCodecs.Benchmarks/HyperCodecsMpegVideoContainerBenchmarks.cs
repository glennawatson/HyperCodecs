// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Containers;
using HyperCodecs.Containers.MpegTs;
using HyperCodecs.Video.MpegVideo;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures startup indexing and packet reads for both MPEG video file layouts.</summary>
public class HyperCodecsMpegVideoContainerBenchmarks
{
    /// <summary>The number of coded video packets per file.</summary>
    private const int PictureCount = 64;

    /// <summary>The number of clock units from one picture to the next.</summary>
    private const int FrameClockTicks = MpegPacketizedElementaryStreamPayloadHeaders.ClockFrequency / 25;

    /// <summary>The destination reused by the simulated player.</summary>
    private readonly MediaPacket _packet = new();

    /// <summary>The prepared file bytes.</summary>
    private byte[] _file = [];

    /// <summary>Gets or sets a value indicating whether video is placed in an MPEG program stream.</summary>
    [Params(false, true)]
    public bool Multiplexed { get; set; }

    /// <summary>Prepares a video file and warms the destination packet storage.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Width = 320;
        const int Height = 240;
        const int Quantizer = 4;
        var picture = new VideoFrame(Width, Height, 0);
        var elementary = new ArrayBufferWriter<byte>();
        MpegVideoIntraEncoder.Encode([picture], new(MediaCodec.Mpeg2Video, MpegVideoFrameRate.FramesPerSecond25, Quantizer), elementary, CancellationToken.None);
        _file = RepeatPicture(elementary.WrittenSpan, Multiplexed);
        _ = IndexAndReadPackets();
    }

    /// <summary>Opens the prepared file and reads every indexed packet.</summary>
    /// <returns>The total bytes read across all packets.</returns>
    /// <exception cref="InvalidOperationException">The benchmark video file could not be opened.</exception>
    [Benchmark]
    public int IndexAndReadPackets()
    {
        using var stream = new MemoryStream(_file, false);
        using var container = MediaContainers.Open(stream) ?? throw new InvalidOperationException("The benchmark MPEG stream did not open.");
        var bytes = 0;
        while (container.ReadPacket(_packet))
        {
            bytes += _packet.Length;
        }

        return bytes;
    }

    /// <summary>Builds a stream of separately seekable copies of the same independent picture.</summary>
    /// <param name="picture">A complete elementary sequence with one t=0 picture.</param>
    /// <param name="multiplexed">Whether to add program stream packet headers.</param>
    /// <returns>The bare or multiplexed video file.</returns>
    private static byte[] RepeatPicture(ReadOnlySpan<byte> picture, bool multiplexed)
    {
        var output = new ArrayBufferWriter<byte>();
        for (var index = 0; index < PictureCount; index++)
        {
            if (multiplexed)
            {
                WriteProgramHeaders(output, picture.Length, index * FrameClockTicks);
            }

            output.Write(picture);
        }

        if (multiplexed)
        {
            output.Write<byte>([0, 0, 1, 0xB9]);
        }

        return output.WrittenSpan.ToArray();
    }

    /// <summary>Appends a pack header and the timestamped video packet header.</summary>
    /// <param name="output">The file being assembled.</param>
    /// <param name="pictureLength">The video bytes to be appended after the headers.</param>
    /// <param name="timestamp">The presentation clock at this picture.</param>
    private static void WriteProgramHeaders(ArrayBufferWriter<byte> output, int pictureLength, long timestamp)
    {
        output.Write<byte>([0, 0, 1, 0xBA, 0x44, 0, 0x04, 0, 0x04, 0x01, 0x86, 0x66, 0xCF, 0xF8]);
        var timing = new MpegTsH264Timing(timestamp, timestamp, 0);
        var headerLength = MpegTsPacketizedElementaryStream.HeaderSize(timing);
        MpegTsPacketizedElementaryStream.WriteHeader(output.GetSpan(headerLength), pictureLength, timing);
        output.Advance(headerLength);
    }
}
