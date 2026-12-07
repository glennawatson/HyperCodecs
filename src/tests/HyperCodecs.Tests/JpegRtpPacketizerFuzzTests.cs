// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Mjpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks bounded generated JPEG marker framing and RTP fragment reassembly.</summary>
public sealed class JpegRtpPacketizerFuzzTests
{
    /// <summary>The number of checked samples in each generated property.</summary>
    private const int FuzzIterations = 128;

    /// <summary>The time limit for each generated property in milliseconds.</summary>
    private const int FuzzTimeoutMilliseconds = 30_000;

    /// <summary>The byte count of the header used by noninitial fragments.</summary>
    private const int MainHeaderBytes = 8;

    /// <summary>The byte count of the header when it includes both eight-bit tables.</summary>
    private const int FirstHeaderBytes = 140;

    /// <summary>The minimum capacity that fits the first header and a complete stuffed byte.</summary>
    private const int MinimumPayloadSize = 142;

    /// <summary>The number of quantization values for the two component tables.</summary>
    private const int TableBytes = 128;

    /// <summary>The reproducible CsCheck state.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The pixel extent of one type 1 coded unit.</summary>
    private const int CodedUnitSize = 16;

    /// <summary>An 8-bit JPEG frame with chroma subsampled in both axes.</summary>
    private static readonly JpegRtpFrameFormat Format = new(CodedUnitSize, CodedUnitSize, JpegRtpSampling.Yuv420, 0);

    /// <summary>Verifies that byte-stuffed scan data survives every fragment boundary at generated payload budgets.</summary>
    /// <param name="cancellationToken">Cancels test input generation and packetization.</param>
    /// <returns>A task that completes after the generated fragments are verified.</returns>
    [Test]
    [Timeout(FuzzTimeoutMilliseconds)]
    public async Task WritePayload_GeneratedStuffedScans_ReassembleWithoutGaps(CancellationToken cancellationToken)
    {
        const int MaximumScanBytes = 4096;
        const int MaximumPayloadSize = 1200;
        var inputs = Gen.Select(Gen.Int[1, MaximumScanBytes], Gen.Int[MinimumPayloadSize, MaximumPayloadSize], static (length, size) => new InputShape(length, size))
            .SelectMany(static shape => Gen.Byte.Array[shape.Length].Select(bytes => new Input(bytes, shape.PayloadSize)));
        var tested = 0;
        var tables = new byte[TableBytes];
        Array.Fill(tables, (byte)1);

        inputs.Sample(
            input =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                tested++;
                return Reassembles(input, tables, cancellationToken);
            },
            seed: Seed,
            iter: FuzzIterations,
            threads: 1);

        await Assert.That(tested).IsGreaterThanOrEqualTo(FuzzIterations);
    }

    /// <summary>Verifies that unexpected in-scan marker codes are rejected rather than transmitted as entropy data.</summary>
    /// <param name="cancellationToken">Cancels test input generation and validation.</param>
    /// <returns>A task that completes after the generated marker mutations are rejected.</returns>
    [Test]
    [Timeout(FuzzTimeoutMilliseconds)]
    public async Task Prepare_GeneratedUnexpectedMarkers_RejectsMutations(CancellationToken cancellationToken)
    {
        const int MaximumMarker = byte.MaxValue - 1;
        var tables = new byte[TableBytes];
        Array.Fill(tables, (byte)1);
        var tested = 0;
        Gen.Int[1, MaximumMarker].Sample(
            marker =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                tested++;
                return RejectsMarker((byte)marker, tables, cancellationToken);
            },
            seed: Seed,
            iter: FuzzIterations,
            threads: 1);

        await Assert.That(tested).IsGreaterThanOrEqualTo(FuzzIterations);
    }

    /// <summary>Verifies every offset and byte length against the original scan.</summary>
    /// <param name="input">The generated raw byte pattern and payload budget.</param>
    /// <param name="tables">The two eight-bit quantization tables.</param>
    /// <param name="cancellationToken">Cancels frame preparation and packetization.</param>
    /// <returns>Whether every fragment matches the corresponding original scan interval.</returns>
    private static bool Reassembles(Input input, byte[] tables, CancellationToken cancellationToken)
    {
        var stuffed = Stuff(input.Bytes);
        var frame = JpegRtpPacketizer.Prepare(stuffed, tables, Format, cancellationToken);
        var payload = new byte[input.PayloadSize];
        var offset = 0;
        while (offset < stuffed.Length)
        {
            var fragment = JpegRtpPacketizer.WritePayload(frame, offset, payload, cancellationToken);
            var headerBytes = offset == 0 ? FirstHeaderBytes : MainHeaderBytes;
            if (!Matches(payload, stuffed, offset, headerBytes, fragment))
            {
                return false;
            }

            offset += fragment.ScanBytesWritten;
        }

        return offset == stuffed.Length;
    }

    /// <summary>Checks the wire offset, scan length, RTP marker flag and payload data for a fragment.</summary>
    /// <param name="payload">The reusable packet buffer, including its unused tail.</param>
    /// <param name="scan">The complete original scan.</param>
    /// <param name="offset">The expected scan byte offset.</param>
    /// <param name="headerBytes">The expected JPEG header size at this offset.</param>
    /// <param name="fragment">The packetizer's reported lengths and marker.</param>
    /// <returns>Whether the payload is exactly the expected next scan fragment.</returns>
    private static bool Matches(ReadOnlySpan<byte> payload, ReadOnlySpan<byte> scan, int offset, int headerBytes, JpegRtpFragment fragment) =>
        BinaryPrimitives.ReadUInt32BigEndian(payload) == (uint)offset
        && fragment.ScanBytesWritten > 0
        && fragment.ScanBytesWritten <= scan.Length - offset
        && fragment.PayloadLength == headerBytes + fragment.ScanBytesWritten
        && fragment.PayloadLength <= payload.Length
        && fragment.IsLast == (offset + fragment.ScanBytesWritten == scan.Length)
        && payload.Slice(headerBytes, fragment.ScanBytesWritten).SequenceEqual(scan.Slice(offset, fragment.ScanBytesWritten));

    /// <summary>Checks error classification for an unexpected code between entropy bytes.</summary>
    /// <param name="marker">The generated nonzero marker code.</param>
    /// <param name="tables">The baseline quantization tables.</param>
    /// <param name="cancellationToken">Cancels frame preparation.</param>
    /// <returns>Whether the marker caused an invalid-data error.</returns>
    private static bool RejectsMarker(byte marker, byte[] tables, CancellationToken cancellationToken)
    {
        try
        {
            _ = JpegRtpPacketizer.Prepare([0x01, 0xFF, marker, 0x02], tables, Format, cancellationToken);
            return false;
        }
        catch (InvalidDataException)
        {
            return true;
        }
    }

    /// <summary>Independently inserts stuffing bytes into an entropy byte pattern.</summary>
    /// <param name="source">The generated entropy bytes.</param>
    /// <returns>The byte-stuffed representation.</returns>
    private static byte[] Stuff(ReadOnlySpan<byte> source)
    {
        const int MaximumExpansion = 2;
        var result = new byte[source.Length * MaximumExpansion];
        var cursor = 0;
        foreach (var value in source)
        {
            result[cursor] = value;
            cursor++;
            if (value != byte.MaxValue)
            {
                continue;
            }

            result[cursor] = 0;
            cursor++;
        }

        return result.AsSpan(0, cursor).ToArray();
    }

    /// <summary>Pairs the generated scan size with the payload capacity.</summary>
    /// <param name="Length">The length before stuffing.</param>
    /// <param name="PayloadSize">The maximum size of a JPEG payload.</param>
    private readonly record struct InputShape(int Length, int PayloadSize);

    /// <summary>A generated entropy byte pattern with a capacity limit.</summary>
    /// <param name="Bytes">The bytes before JPEG stuffing.</param>
    /// <param name="PayloadSize">The maximum size of a JPEG payload.</param>
    private sealed record Input(byte[] Bytes, int PayloadSize);
}
