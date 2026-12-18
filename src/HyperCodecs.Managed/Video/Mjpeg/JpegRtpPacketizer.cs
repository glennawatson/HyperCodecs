// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Mjpeg;

/// <summary>Writes RFC 2435 payloads for non-interlaced baseline sequential Motion JPEG.</summary>
public static class JpegRtpPacketizer
{
    /// <summary>The size of the main RFC 2435 section 3.1 JPEG header.</summary>
    private const int MainHeaderBytes = 8;

    /// <summary>The size of the optional restart header.</summary>
    private const int RestartHeaderBytes = 4;

    /// <summary>The byte offset of the restart flags and count field.</summary>
    private const int RestartFlagsOffset = sizeof(ushort);

    /// <summary>The number of bytes before the quantization table data.</summary>
    private const int QuantizationHeaderBytes = 4;

    /// <summary>The length of the two 64-coefficient eight-bit quantization tables.</summary>
    private const int QuantizationTableBytes = 128;

    /// <summary>The frame length permitted by the 24-bit offset and final fragment length.</summary>
    private const int MaximumScanBytes = 0x0100_0000;

    /// <summary>The number of pixels each unit of width or height represents.</summary>
    private const int DimensionUnit = 8;

    /// <summary>The largest representable width or height.</summary>
    private const int MaximumDimension = byte.MaxValue * DimensionUnit;

    /// <summary>The type field offset in the main header.</summary>
    private const int TypeOffset = 4;

    /// <summary>The Q field offset in the main header.</summary>
    private const int QualityOffset = 5;

    /// <summary>The width field offset in the main header.</summary>
    private const int WidthOffset = 6;

    /// <summary>The height field offset in the main header.</summary>
    private const int HeightOffset = 7;

    /// <summary>The type increment that signals restart markers.</summary>
    private const byte RestartTypeOffset = 64;

    /// <summary>The Q value that transmits the tables independently in every frame.</summary>
    private const byte DynamicQuality = byte.MaxValue;

    /// <summary>Sets F, L and all restart-count bits to indicate reassembly before decoding.</summary>
    private const ushort RestartReassembly = ushort.MaxValue;

    /// <summary>Checks the frame parameters and scan boundaries without copying the input bytes.</summary>
    /// <param name="scan">One Y/Cb/Cr scan with the T.81 Annex K.3 Huffman tables, without SOI or SOS. EOI is optional.</param>
    /// <param name="quantizationTables">The 64 luma values followed by the 64 chroma values, nonzero and in zigzag order.</param>
    /// <param name="format">The actual dimensions, chroma sampling and coded unit restart interval.</param>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <returns>The frame to pass to one or more payload writes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The geometry, sampling or buffer lengths are not representable.</exception>
    /// <exception cref="ArgumentException">A quantization coefficient is zero.</exception>
    /// <exception cref="InvalidDataException">The scan has invalid stuffing or marker boundaries.</exception>
    /// <remarks>Keep both inputs unchanged while using the returned frame. This method does not Huffman-decode the scan.</remarks>
    public static JpegRtpFrame Prepare(
        ReadOnlySpan<byte> scan,
        ReadOnlySpan<byte> quantizationTables,
        JpegRtpFrameFormat format,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateDimension(format.Width);
        ValidateDimension(format.Height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((byte)format.Sampling, (byte)JpegRtpSampling.Yuv420, nameof(format));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(scan.Length, nameof(scan));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(scan.Length, MaximumScanBytes, nameof(scan));
        ArgumentOutOfRangeException.ThrowIfNotEqual(quantizationTables.Length, QuantizationTableBytes, nameof(quantizationTables));
        if (quantizationTables.Contains((byte)0))
        {
            throw new ArgumentException("JPEG quantization coefficients must be nonzero.", nameof(quantizationTables));
        }

        JpegRtpScan.Validate(scan, format, cancellationToken);
        return new(scan, quantizationTables, format);
    }

    /// <summary>Writes the next JPEG fragment into a single RTP payload buffer.</summary>
    /// <param name="frame">A prepared JPEG frame.</param>
    /// <param name="fragmentOffset">The number of scan bytes sent in preceding fragments. Start at zero and add each returned scan byte count.</param>
    /// <param name="destination">A payload buffer that does not overlap the input and fits the JPEG headers and at least one data byte.</param>
    /// <param name="cancellationToken">Cancels before writing.</param>
    /// <returns>The written payload length, consumed scan length and enclosing RTP marker flag.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The offset is outside the scan or the destination cannot fit the next fragment.</exception>
    /// <exception cref="ArgumentException">The payload overlaps the scan or quantization tables.</exception>
    public static JpegRtpFragment WritePayload(
        scoped in JpegRtpFrame frame,
        int fragmentOffset,
        scoped Span<byte> destination,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegative(fragmentOffset);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(fragmentOffset, frame.ScanLength);

        var headerBytes = GetHeaderSize(frame.Format.RestartInterval, fragmentOffset);
        var remaining = frame.Scan[fragmentOffset..];
        var scanBytes = GetFragmentSize(remaining, destination.Length - headerBytes);
        var packet = destination[..(headerBytes + scanBytes)];
        if (packet.Overlaps(frame.Scan) || packet.Overlaps(frame.Tables))
        {
            throw new ArgumentException("The RTP payload must not overwrite bytes in the prepared JPEG frame.", nameof(destination));
        }

        WriteHeaders(frame, fragmentOffset, packet);
        remaining[..scanBytes].CopyTo(packet[headerBytes..]);
        return new(packet.Length, scanBytes, scanBytes == remaining.Length);
    }

    /// <summary>Checks that a dimension fits in the RFC 2435 section 3.1.5 and 3.1.6 unit fields.</summary>
    /// <param name="dimension">The pixel count along one axis.</param>
    /// <exception cref="ArgumentOutOfRangeException">The dimension is not a representable positive multiple of eight.</exception>
    private static void ValidateDimension(int dimension)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dimension);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(dimension, MaximumDimension);
        ArgumentOutOfRangeException.ThrowIfNotEqual(dimension % DimensionUnit, 0, nameof(dimension));
    }

    /// <summary>Measures the headers for this offset, including the first fragment's tables.</summary>
    /// <param name="restartInterval">The restart interval, or zero.</param>
    /// <param name="fragmentOffset">The scan byte offset.</param>
    /// <returns>The total length before the scan bytes.</returns>
    private static int GetHeaderSize(ushort restartInterval, int fragmentOffset)
    {
        var restartBytes = restartInterval == 0 ? 0 : RestartHeaderBytes;
        var tableBytes = fragmentOffset == 0 ? QuantizationHeaderBytes + QuantizationTableBytes : 0;
        return MainHeaderBytes + restartBytes + tableBytes;
    }

    /// <summary>Fits the scan data into the payload without splitting a stuffed byte or marker's final pair.</summary>
    /// <param name="scan">The remainder of the scan.</param>
    /// <param name="capacity">The bytes left after the headers.</param>
    /// <returns>The number of scan bytes to write.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The capacity cannot fit the next complete byte.</exception>
    private static int GetFragmentSize(ReadOnlySpan<byte> scan, int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        var count = Math.Min(scan.Length, capacity);
        if (count < scan.Length && scan[count - 1] == JpegRtpScan.MarkerPrefix && scan[count] != JpegRtpScan.MarkerPrefix)
        {
            count--;
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        return count;
    }

    /// <summary>Writes the headers in the wire order required by RFC 2435 section 3.1.</summary>
    /// <param name="frame">The frame parameters and tables.</param>
    /// <param name="fragmentOffset">The scan byte offset.</param>
    /// <param name="packet">The payload with room for all headers.</param>
    private static void WriteHeaders(scoped in JpegRtpFrame frame, int fragmentOffset, scoped Span<byte> packet)
    {
        // The 24-bit offset leaves the high byte zero for the progressive type-specific field.
        BinaryPrimitives.WriteUInt32BigEndian(packet, (uint)fragmentOffset);
        var restartInterval = frame.Format.RestartInterval;
        packet[TypeOffset] = (byte)((byte)frame.Format.Sampling + (restartInterval == 0 ? 0 : RestartTypeOffset));
        packet[QualityOffset] = DynamicQuality;
        packet[WidthOffset] = (byte)(frame.Format.Width / DimensionUnit);
        packet[HeightOffset] = (byte)(frame.Format.Height / DimensionUnit);
        var extra = packet[MainHeaderBytes..];
        if (restartInterval != 0)
        {
            BinaryPrimitives.WriteUInt16BigEndian(extra, restartInterval);
            BinaryPrimitives.WriteUInt16BigEndian(extra[RestartFlagsOffset..], RestartReassembly);
            extra = extra[RestartHeaderBytes..];
        }

        if (fragmentOffset != 0)
        {
            return;
        }

        // The two high bytes stay zero: MBZ and 8-bit precision for both tables.
        BinaryPrimitives.WriteUInt32BigEndian(extra, QuantizationTableBytes);
        frame.Tables.CopyTo(extra[QuantizationHeaderBytes..]);
    }
}
