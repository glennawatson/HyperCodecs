// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Mjpeg;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures validation and packetization of authored baseline Motion JPEG scans.</summary>
public class JpegRtpPacketizerBenchmarks
{
    /// <summary>A small single-packet frame.</summary>
    private const int Thumbnail = 128;

    /// <summary>A multiple-packet frame.</summary>
    private const int Medium = 512;

    /// <summary>A larger multi-packet frame with common HD width.</summary>
    private const int Large = 1920;

    /// <summary>The height of the larger video frame.</summary>
    private const int LargeHeight = 1080;

    /// <summary>The luma dimension of a square type 1 coded unit.</summary>
    private const int CodedUnitSize = 16;

    /// <summary>A payload budget that leaves room for common RTP and network headers.</summary>
    private const int PayloadBudget = 1200;

    /// <summary>The size of the two eight-bit quantization tables.</summary>
    private const int TableBytes = 128;

    /// <summary>The caller-owned payload storage reused for each fragment.</summary>
    private readonly byte[] _payload = new byte[PayloadBudget];

    /// <summary>The table data shared by the generated frames.</summary>
    private readonly byte[] _tables = new byte[TableBytes];

    /// <summary>The authored baseline entropy scan.</summary>
    private byte[] _scan = [];

    /// <summary>The negotiated frame description.</summary>
    private JpegRtpFrameFormat _format;

    /// <summary>Gets or sets the luma width to benchmark.</summary>
    [Params(Thumbnail, Medium, Large)]
    public int Width { get; set; }

    /// <summary>Writes a baseline scan of zero coefficients using the T.81 Annex K.3 codes.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var height = Width == Large ? LargeHeight : Width;
        _format = new(Width, height, JpegRtpSampling.Yuv420, 0);
        Array.Fill(_tables, (byte)1);

        ReadOnlySpan<byte> unit = [0x28, 0xA2, 0x8A, 0x00];
        _scan = new byte[(((Width - 1) / CodedUnitSize) + 1) * (((height - 1) / CodedUnitSize) + 1) * unit.Length];
        for (var offset = 0; offset < _scan.Length; offset += unit.Length)
        {
            unit.CopyTo(_scan.AsSpan(offset));
        }
    }

    /// <summary>Prepares one frame and writes its complete JPEG payload sequence.</summary>
    /// <returns>The number of transmitted bytes excluding RTP headers.</returns>
    [Benchmark]
    public int PacketizeFrame()
    {
        var frame = JpegRtpPacketizer.Prepare(_scan, _tables, _format, CancellationToken.None);
        var position = 0;
        var transmitted = 0;
        while (position < frame.ScanLength)
        {
            var fragment = JpegRtpPacketizer.WritePayload(frame, position, _payload, CancellationToken.None);
            position += fragment.ScanBytesWritten;
            transmitted += fragment.PayloadLength;
        }

        return transmitted;
    }
}
