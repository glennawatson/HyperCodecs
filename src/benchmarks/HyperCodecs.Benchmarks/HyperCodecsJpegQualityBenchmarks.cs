// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures header-only JPEG quality estimates and malformed header rejection.</summary>
public class HyperCodecsJpegQualityBenchmarks
{
    /// <summary>A baseline JPEG with standard luminance and chrominance tables.</summary>
    private byte[] _encoded = [];

    /// <summary>The same frame with a large application segment before the first table.</summary>
    private byte[] _metadata = [];

    /// <summary>A twelve-bit frame header with a wide table.</summary>
    private byte[] _wide = [];

    /// <summary>Prepares the complete or partial headers outside the measured operation.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Side = 257;
        const int Quality = 82;
        const int ApplicationLength = 65_000;
        var size = new ImageSize(Side, Side);
        var writer = new ArrayBufferWriter<byte>();
        JpegEncoder.Encode(new byte[size.RedGreenBlueAlphaByteCount], size, Quality, JpegChromaSubsampling.Yuv420, writer, CancellationToken.None);
        _encoded = writer.WrittenSpan.ToArray();

        writer.ResetWrittenCount();
        writer.Write(_encoded.AsSpan(0, sizeof(ushort)));
        JpegEncoderMarkers.WriteSegmentPrefix(writer, JpegMarker.Application15, ApplicationLength);
        writer.GetSpan(ApplicationLength)[..ApplicationLength].Fill(byte.MaxValue);
        writer.Advance(ApplicationLength);
        writer.Write(_encoded.AsSpan(sizeof(ushort)));
        _metadata = writer.WrittenSpan.ToArray();

        writer.ResetWrittenCount();
        writer.Write<byte>([0xFF, 0xD8]);
        const int WideEntryBytes = JpegDiscreteCosineTransformOrder.Coefficients * sizeof(ushort);
        JpegEncoderMarkers.WriteSegmentPrefix(writer, JpegMarker.DefineQuantisationTable, 1 + WideEntryBytes);
        var table = writer.GetSpan(1 + WideEntryBytes);
        table[0] = 0x10;
        table.Slice(1, WideEntryBytes).Fill(0x06);
        writer.Advance(1 + WideEntryBytes);
        writer.Write<byte>([0xFF, 0xC1, 0x00, 0x0B, 0x0C, 0x00, 0x01, 0x00, 0x01, 0x01, 0x01, 0x11, 0x00]);
        writer.Write<byte>([0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00, 0x3F, 0x00]);
        _wide = writer.WrittenSpan.ToArray();
    }

    /// <summary>Reads the primary table in a complete baseline image.</summary>
    /// <returns>The estimated quality.</returns>
    [Benchmark]
    public int EstimateBaseline() => JpegQuality.TryEstimate(_encoded, out var quality, CancellationToken.None) ? quality : -1;

    /// <summary>Skips a large application segment without scanning its payload.</summary>
    /// <returns>The estimated quality.</returns>
    [Benchmark]
    public int EstimateWithMetadata() => JpegQuality.TryEstimate(_metadata, out var quality, CancellationToken.None) ? quality : -1;

    /// <summary>Reads the big-endian sixteen-bit table in an extended frame header.</summary>
    /// <returns>The estimated quality.</returns>
    [Benchmark]
    public int EstimateWideTable() => JpegQuality.TryEstimate(_wide, out var quality, CancellationToken.None) ? quality : -1;

    /// <summary>Rejects a truncated DQT payload without throwing.</summary>
    /// <returns>Whether the truncated input supplied an estimate.</returns>
    [Benchmark]
    public bool RejectTruncatedTable()
    {
        const int PrefixBytes = 16;
        return JpegQuality.TryEstimate(_wide.AsSpan(0, PrefixBytes), out _, CancellationToken.None);
    }
}
