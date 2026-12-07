// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Mjpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks RFC 2435 wire bytes, packet limits, restart markers and the final RTP marker flag.</summary>
public sealed class JpegRtpPacketizerTests
{
    /// <summary>The primary header plus the optional dynamic table header.</summary>
    private const int TableOffset = 12;

    /// <summary>The number of entries in the luma or chroma table.</summary>
    private const int TableLength = 64;

    /// <summary>The first scan's payload offset when restart markers are disabled.</summary>
    private const int FirstScanOffset = TableOffset + TableLength + TableLength;

    /// <summary>The header length without quantization tables or restart information.</summary>
    private const int MainHeaderLength = 8;

    /// <summary>The horizontal extent of one type 0 coded unit.</summary>
    private const int OneUnitWidth = 16;

    /// <summary>The vertical extent of one type 0 coded unit.</summary>
    private const int OneUnitHeight = 8;

    /// <summary>An RFC 2435 type 0 scan with one coded unit.</summary>
    private static readonly JpegRtpFrameFormat OneUnit422 = new(OneUnitWidth, OneUnitHeight, JpegRtpSampling.Yuv422, 0);

    /// <summary>Checks that only the first packet carries dynamic tables, and only the final packet sets the marker.</summary>
    /// <param name="cancellationToken">Cancels frame validation and writing.</param>
    /// <returns>A task that completes after the exact payloads match.</returns>
    [Test]
    public async Task WritePayload_DynamicTables_FragmentOffsetsAndMarkerMatch(CancellationToken cancellationToken)
    {
        // Two zero Y blocks and one zero block per chroma plane, using T.81 Annex K.3 codes.
        byte[] scan = [0x28, 0xA0, 0x0F];
        const int InitialScanBytes = 2;
        var tables = CreateTables();
        var firstBytes = new byte[FirstScanOffset + InitialScanBytes];
        var lastBytes = new byte[MainHeaderLength + 1];
        var frame = JpegRtpPacketizer.Prepare(scan, tables, OneUnit422, cancellationToken);

        var first = JpegRtpPacketizer.WritePayload(frame, 0, firstBytes, cancellationToken);
        var last = JpegRtpPacketizer.WritePayload(frame, first.ScanBytesWritten, lastBytes, cancellationToken);

        await Assert.That(first).IsEqualTo(new(firstBytes.Length, InitialScanBytes, false));
        await Assert.That(last).IsEqualTo(new(lastBytes.Length, 1, true));
        await Assert.That(Convert.ToHexString(firstBytes.AsSpan(0, TableOffset))).IsEqualTo("0000000000FF020100000080");
        await Assert.That(firstBytes.AsSpan(TableOffset, tables.Length).SequenceEqual(tables)).IsTrue();
        await Assert.That(Convert.ToHexString(firstBytes.AsSpan(FirstScanOffset))).IsEqualTo("28A0");
        await Assert.That(Convert.ToHexString(lastBytes)).IsEqualTo("0000000200FF02010F");
    }

    /// <summary>Checks type 1 and 8-pixel dimension units on a single progressive 4:2:0 payload.</summary>
    /// <param name="cancellationToken">Cancels frame validation and writing.</param>
    /// <returns>A task that completes after the type 1 payload matches.</returns>
    [Test]
    public async Task WritePayload_Yuv420_UsesFixedTypeOne(CancellationToken cancellationToken)
    {
        const int Dimension = 16;
        byte[] scan = [0x28, 0xA2, 0x8A, 0x00];
        var payload = new byte[FirstScanOffset + scan.Length];
        var format = new JpegRtpFrameFormat(Dimension, Dimension, JpegRtpSampling.Yuv420, 0);
        var frame = JpegRtpPacketizer.Prepare(scan, CreateTables(), format, cancellationToken);

        var fragment = JpegRtpPacketizer.WritePayload(frame, 0, payload, cancellationToken);

        await Assert.That(fragment).IsEqualTo(new(payload.Length, scan.Length, true));
        await Assert.That(Convert.ToHexString(payload.AsSpan(0, TableOffset))).IsEqualTo("0000000001FF020200000080");
        await Assert.That(payload.AsSpan(FirstScanOffset).SequenceEqual(scan)).IsTrue();
    }

    /// <summary>Checks the entire 24-bit offset and maximum dimension fields, without truncating high bits.</summary>
    /// <param name="cancellationToken">Cancels frame validation and writing.</param>
    /// <returns>A task that completes once the expected header matches.</returns>
    [Test]
    public async Task WritePayload_LaterFragment_WritesFullNetworkOrderOffset(CancellationToken cancellationToken)
    {
        const int Dimension = 2040;
        const int Offset = 0x0001_2345;
        var scan = new byte[Offset + 1];
        var format = new JpegRtpFrameFormat(Dimension, Dimension, JpegRtpSampling.Yuv420, 0);
        var frame = JpegRtpPacketizer.Prepare(scan, CreateTables(), format, cancellationToken);
        var payload = new byte[MainHeaderLength + 1];

        var fragment = JpegRtpPacketizer.WritePayload(frame, Offset, payload, cancellationToken);

        await Assert.That(fragment).IsEqualTo(new(payload.Length, 1, true));
        await Assert.That(Convert.ToHexString(payload)).IsEqualTo("0001234501FFFFFF00");
    }

    /// <summary>Checks type 64, the reassembly-only restart flags and preservation of the restart and EOI codes.</summary>
    /// <param name="cancellationToken">Cancels frame validation and writing.</param>
    /// <returns>A task that completes after both restart-aware fragments match.</returns>
    [Test]
    public async Task WritePayload_RestartMarkerBoundary_KeepsMarkerTogether(CancellationToken cancellationToken)
    {
        const int RestartWidth = 32;
        const int RestartBytes = 4;
        const int FirstUnitBytes = 3;
        byte[] scan = [0x28, 0xA0, 0x0F, 0xFF, 0xD0, 0x28, 0xA0, 0x0F, 0xFF, 0xD9];
        var payload = new byte[FirstScanOffset + RestartBytes + FirstUnitBytes + 1];
        var format = OneUnit422 with { Width = RestartWidth, RestartInterval = 1 };
        var frame = JpegRtpPacketizer.Prepare(scan, CreateTables(), format, cancellationToken);

        var first = JpegRtpPacketizer.WritePayload(frame, 0, payload, cancellationToken);
        var firstPrefix = Convert.ToHexString(payload.AsSpan(0, TableOffset + RestartBytes));
        var last = JpegRtpPacketizer.WritePayload(frame, first.ScanBytesWritten, payload, cancellationToken);

        await Assert.That(first.ScanBytesWritten).IsEqualTo(FirstUnitBytes);
        await Assert.That(first.IsLast).IsFalse();
        await Assert.That(firstPrefix).IsEqualTo("0000000040FF04010001FFFF00000080");
        await Assert.That(last.IsLast).IsTrue();
        await Assert.That(Convert.ToHexString(payload.AsSpan(0, last.PayloadLength))).IsEqualTo("0000000340FF04010001FFFFFFD028A00FFFD9");
    }

    /// <summary>Rejects truncated markers, invalid stuffing and unexpected markers without writing any data.</summary>
    /// <param name="scanHex">The scan with invalid marker framing.</param>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <returns>A task that completes after the scan is rejected.</returns>
    [Test]
    [Arguments("28FF")]
    [Arguments("28FFFF00")]
    [Arguments("28FFD0")]
    [Arguments("28FFD901")]
    [Arguments("FFD9")]
    public async Task Prepare_InvalidMarkerFraming_Throws(string scanHex, CancellationToken cancellationToken)
    {
        var scan = Convert.FromHexString(scanHex);
        await Assert.That(() =>
        {
            _ = JpegRtpPacketizer.Prepare(scan, CreateTables(), OneUnit422, cancellationToken);
        }).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an incomplete restart sequence, even if it ends without an EOI marker.</summary>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <returns>A task that completes after the missing restart marker is rejected.</returns>
    [Test]
    public async Task Prepare_DeclaredRestartMissing_Throws(CancellationToken cancellationToken)
    {
        const int RestartWidth = 32;
        var format = OneUnit422 with { Width = RestartWidth, RestartInterval = 1 };
        await Assert.That(() =>
        {
            _ = JpegRtpPacketizer.Prepare([0x28, 0xA0, 0x0F], CreateTables(), format, cancellationToken);
        }).Throws<InvalidDataException>();
    }

    /// <summary>Rejects widths that would be rounded or overflow the one-byte dimension units.</summary>
    /// <param name="width">The unsupported width.</param>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <returns>A task that completes after the geometry is rejected.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(15)]
    [Arguments(2048)]
    public async Task Prepare_WidthCannotBeRepresented_Throws(int width, CancellationToken cancellationToken)
    {
        var format = OneUnit422 with { Width = width };
        await Assert.That(() =>
        {
            _ = JpegRtpPacketizer.Prepare([0x01], CreateTables(), format, cancellationToken);
        }).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects a zero quantization divisor before a frame is available for writing.</summary>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <returns>A task that completes after the invalid table is rejected.</returns>
    [Test]
    public async Task Prepare_ZeroQuantizationCoefficient_Throws(CancellationToken cancellationToken)
    {
        var tables = CreateTables();
        tables[^1] = 0;
        await Assert.That(() =>
        {
            _ = JpegRtpPacketizer.Prepare([0x01], tables, OneUnit422, cancellationToken);
        }).Throws<ArgumentException>();
    }

    /// <summary>Rejects a payload that can hold only half of its first stuffed byte.</summary>
    /// <param name="cancellationToken">Cancels validation and writing.</param>
    /// <returns>A task that completes after the small destination is rejected untouched.</returns>
    [Test]
    public async Task WritePayload_StuffedByteDoesNotFit_LeavesDestinationUntouched(CancellationToken cancellationToken)
    {
        var payload = new byte[FirstScanOffset + 1];
        await Assert.That(() => WriteFirstPayload([0xFF, 0x00], payload, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(payload.AsSpan().IndexOfAnyExcept((byte)0)).IsEqualTo(-1);
    }

    /// <summary>Preserves the underlying source if a caller mistakenly uses it as the payload buffer.</summary>
    /// <param name="tablesOverlap">Whether the tables, rather than the scan, share the payload storage.</param>
    /// <param name="cancellationToken">Cancels frame validation and writing.</param>
    /// <returns>A task that completes once the overlapping write is rejected.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WritePayload_AliasesPreparedData_ThrowsBeforeWriting(bool tablesOverlap, CancellationToken cancellationToken)
    {
        var payload = new byte[FirstScanOffset + sizeof(ushort) + 1];
        Array.Fill(payload, byte.MaxValue);
        payload[^1] = 0;
        await Assert.That(() => WriteOverlappingPayload(payload, tablesOverlap, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(payload.AsSpan(0, payload.Length - 1).IndexOfAnyExcept(byte.MaxValue)).IsEqualTo(-1);
        await Assert.That(payload[^1]).IsEqualTo((byte)0);
    }

    /// <summary>Checks that pre-cancelled writes do not produce a partial payload.</summary>
    /// <returns>A task that completes after cancellation is observed.</returns>
    [Test]
    public async Task WritePayload_PreCancelled_LeavesDestinationUntouched()
    {
        var payload = new byte[FirstScanOffset + 1];
        await Assert.That(() => WriteFirstPayload([0x01], payload, new(canceled: true))).Throws<OperationCanceledException>();
        await Assert.That(payload.AsSpan().IndexOfAnyExcept((byte)0)).IsEqualTo(-1);
    }

    /// <summary>Uses a small, distinct value for each of the two table entries.</summary>
    /// <returns>The luma and chroma table data in transmission order.</returns>
    private static byte[] CreateTables()
    {
        const byte ChromaStep = 7;
        var tables = new byte[TableLength + TableLength];
        tables.AsSpan(0, TableLength).Fill(1);
        tables.AsSpan(TableLength).Fill(ChromaStep);
        return tables;
    }

    /// <summary>Prepares a test scan before trying to write a payload with the given bounds and token.</summary>
    /// <param name="scan">The scan to prepare.</param>
    /// <param name="payload">The payload's writable memory.</param>
    /// <param name="cancellationToken">Cancels the payload write.</param>
    private static void WriteFirstPayload(ReadOnlySpan<byte> scan, Span<byte> payload, CancellationToken cancellationToken)
    {
        var frame = JpegRtpPacketizer.Prepare(scan, CreateTables(), OneUnit422, CancellationToken.None);
        _ = JpegRtpPacketizer.WritePayload(frame, 0, payload, cancellationToken);
    }

    /// <summary>Asks the writer to write into the frame's own scan or table storage.</summary>
    /// <param name="payload">The shared input and output memory.</param>
    /// <param name="tablesOverlap">Whether the destination overlaps the tables instead of the scan.</param>
    /// <param name="cancellationToken">Cancels validation and writing.</param>
    private static void WriteOverlappingPayload(byte[] payload, bool tablesOverlap, CancellationToken cancellationToken)
    {
        // Put the FF prefix inside the destination and its stuffing byte just outside it.
        ReadOnlySpan<byte> scan = tablesOverlap ? [0xFF, 0x00] : payload.AsSpan(payload.Length - sizeof(ushort));
        var destination = payload.AsSpan(0, payload.Length - 1);
        ReadOnlySpan<byte> tables = tablesOverlap ? payload.AsSpan(0, TableLength + TableLength) : CreateTables();
        var frame = JpegRtpPacketizer.Prepare(scan, tables, OneUnit422, cancellationToken);
        _ = JpegRtpPacketizer.WritePayload(frame, 0, destination, cancellationToken);
    }
}
