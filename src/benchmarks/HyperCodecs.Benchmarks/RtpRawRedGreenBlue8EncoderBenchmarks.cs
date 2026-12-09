// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Video.Rtp;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures one RGB8 frame packetized into a reusable UDP payload buffer.</summary>
public class RtpRawRedGreenBlue8EncoderBenchmarks
{
    /// <summary>The width of the sampled 1080p frame.</summary>
    private const int Width = 1_920;

    /// <summary>The height of the sampled 1080p frame.</summary>
    private const int Height = 1_080;

    /// <summary>The number of bytes per packed RGB8 pixel.</summary>
    private const int PixelBytes = 3;

    /// <summary>A small packet budget to exercise short fragments.</summary>
    private const int SmallPacket = 512;

    /// <summary>A conservative packet budget for network tunnels.</summary>
    private const int TunnelPacket = 1_200;

    /// <summary>A jumbo-frame budget to exercise multi-line packets.</summary>
    private const int JumboPacket = 8_960;

    /// <summary>The negotiated dynamic RTP payload type.</summary>
    private const byte PayloadType = 96;

    /// <summary>The deterministic source frame.</summary>
    private byte[] _pixels = [];

    /// <summary>The reusable packet buffer.</summary>
    private byte[] _packet = [];

    /// <summary>Gets or sets the byte budget per RTP packet.</summary>
    [Params(SmallPacket, TunnelPacket, JumboPacket)]
    public int PacketBytes { get; set; }

    /// <summary>Allocates the frame and packet buffer outside the measured operation.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 0x4175;
        _pixels = new byte[Width * Height * PixelBytes];
        new SeededRandom(Seed).NextBytes(_pixels);
        _packet = new byte[PacketBytes];
    }

    /// <summary>Packetizes a complete frame without collecting the emitted packets.</summary>
    /// <returns>The RTP bytes emitted across all packets.</returns>
    [Benchmark]
    public int EncodeFrame()
    {
        var frame = new RtpRawRedGreenBlue8Frame(Width, Height, 0);
        var header = new RtpRawPacketHeader(0, 1, PayloadType);
        var totalBytes = 0;
        var pixelOffset = 0;
        while (pixelOffset < Width * Height)
        {
            var result = RtpRawRedGreenBlue8Encoder.EncodePacket(_pixels, frame, header, pixelOffset, _packet, CancellationToken.None);
            totalBytes += result.BytesWritten;
            pixelOffset = result.NextPixelOffset;
            header = header with { SequenceNumber = header.SequenceNumber + 1 };
        }

        return totalBytes;
    }
}
