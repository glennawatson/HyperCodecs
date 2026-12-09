// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Video.Rtp;

namespace HyperCodecs.Tests;

/// <summary>Checks RFC 4175 RGB8 packet layout and fragmentation.</summary>
public sealed class RtpRawRedGreenBlue8EncoderTests
{
    /// <summary>The minimum packet length for a single RGB8 pixel group.</summary>
    private const int MinimumPacketLength = 23;

    /// <summary>The stream's negotiated dynamic payload type.</summary>
    private const byte PayloadType = 96;

    /// <summary>The arbitrary synchronization source used in wire assertions.</summary>
    private const uint SynchronizationSource = 0xA0B0C0D0;

    /// <summary>The arbitrary frame timestamp used in wire assertions.</summary>
    private const uint Timestamp = 0x01020304;

    /// <summary>The size in bytes of a packed RGB8 pixel.</summary>
    private const int PixelBytes = 3;

    /// <summary>Checks that both scan-line headers precede the pixel data and only the first has the continuation bit.</summary>
    /// <param name="cancellationToken">Cancels packet writing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePacket_TwoLines_WritesExactPacket(CancellationToken cancellationToken)
    {
        const int Side = 2;
        const uint Sequence = 0x1234ABCD;
        const string ExpectedPacket = "80E0ABCD01020304A0B0C0D012340006000080000006000100000102030405060708090A0B0C";
        var pixels = Convert.FromHexString("0102030405060708090A0B0C");
        var output = new byte[ExpectedPacket.Length];
        var result = RtpRawRedGreenBlue8Encoder.EncodePacket(pixels, new(Side, Side, Timestamp), new(Sequence, SynchronizationSource, PayloadType), 0, output, cancellationToken);

        await Assert.That(result).IsEqualTo(new(ExpectedPacket.Length / Side, Side * Side, true));
        await Assert.That(Convert.ToHexString(output.AsSpan(0, result.BytesWritten))).IsEqualTo(ExpectedPacket);
        await Assert.That(output.AsSpan(result.BytesWritten).IndexOfAnyExcept((byte)0)).IsEqualTo(-1);
    }

    /// <summary>Checks the offsets, timestamp, sequence wrap, and marker for a line split across two packets.</summary>
    /// <param name="cancellationToken">Cancels packet writing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePacket_OnePixelCapacity_SplitsAtPixelBoundaries(CancellationToken cancellationToken)
    {
        const int Width = 2;
        const string FirstPacket = "8060FFFF01020304A0B0C0D0FFFF000300000000010203";
        const string LastPacket = "80E0000001020304A0B0C0D00000000300000001040506";
        var pixels = Convert.FromHexString("010203040506");
        var output = new byte[MinimumPacketLength];
        var frame = new RtpRawRedGreenBlue8Frame(Width, 1, Timestamp);

        var first = RtpRawRedGreenBlue8Encoder.EncodePacket(pixels, frame, new(uint.MaxValue, SynchronizationSource, PayloadType), 0, output, cancellationToken);
        await Assert.That(first).IsEqualTo(new(MinimumPacketLength, 1, false));
        await Assert.That(Convert.ToHexString(output)).IsEqualTo(FirstPacket);

        var last = RtpRawRedGreenBlue8Encoder.EncodePacket(pixels, frame, new(0, SynchronizationSource, PayloadType), first.NextPixelOffset, output, cancellationToken);
        await Assert.That(last).IsEqualTo(new(MinimumPacketLength, Width, true));
        await Assert.That(Convert.ToHexString(output)).IsEqualTo(LastPacket);
    }

    /// <summary>Checks that a large destination cannot produce a packet that exceeds the IPv4 UDP size limit.</summary>
    /// <param name="cancellationToken">Cancels packet writing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePacket_LongestScanLine_StopsAtDatagramLimit(CancellationToken cancellationToken)
    {
        const int FirstPacketPixels = 21_829;
        const int FirstPacketBytes = 65_507;
        const int SegmentLengthOffset = 14;
        const int Width = short.MaxValue;
        var input = new byte[Width * PixelBytes];
        var output = new byte[input.Length];
        var frame = new RtpRawRedGreenBlue8Frame(Width, 1, Timestamp);
        var header = new RtpRawPacketHeader(0, SynchronizationSource, PayloadType);
        var result = RtpRawRedGreenBlue8Encoder.EncodePacket(input, frame, header, 0, output, cancellationToken);

        await Assert.That(result).IsEqualTo(new(FirstPacketBytes, FirstPacketPixels, false));
        await Assert.That(output[SegmentLengthOffset]).IsEqualTo((byte)0xFF);
        await Assert.That(output[SegmentLengthOffset + 1]).IsEqualTo((byte)0xCF);
    }

    /// <summary>Checks that invalid geometry, byte counts, offsets, and capacities fail before writing.</summary>
    /// <param name="width">The advertised frame width.</param>
    /// <param name="height">The advertised frame height.</param>
    /// <param name="pixelLength">The supplied source byte count.</param>
    /// <param name="firstPixel">The offset where packetization starts.</param>
    /// <param name="capacity">The writable packet capacity.</param>
    /// <param name="payloadType">The dynamic RTP payload type.</param>
    /// <param name="cancellationToken">Cancels packet writing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 1, PixelBytes, 0, MinimumPacketLength, PayloadType)]
    [Arguments(1, 0, PixelBytes, 0, MinimumPacketLength, PayloadType)]
    [Arguments(short.MaxValue + 1, 1, PixelBytes, 0, MinimumPacketLength, PayloadType)]
    [Arguments(1, short.MaxValue + 1, PixelBytes, 0, MinimumPacketLength, PayloadType)]
    [Arguments(1, 1, PixelBytes - 1, 0, MinimumPacketLength, PayloadType)]
    [Arguments(1, 1, PixelBytes, -1, MinimumPacketLength, PayloadType)]
    [Arguments(1, 1, PixelBytes, 1, MinimumPacketLength, PayloadType)]
    [Arguments(1, 1, PixelBytes, 0, MinimumPacketLength - 1, PayloadType)]
    [Arguments(1, 1, PixelBytes, 0, MinimumPacketLength, (byte)(PayloadType - 1))]
    [Arguments(1, 1, PixelBytes, 0, MinimumPacketLength, (byte)0x80)]
    public async Task EncodePacket_InvalidArguments_LeavesOutputUntouched(
        int width,
        int height,
        int pixelLength,
        int firstPixel,
        int capacity,
        byte payloadType,
        CancellationToken cancellationToken)
    {
        var input = new byte[pixelLength];
        var output = new byte[capacity];
        var frame = new RtpRawRedGreenBlue8Frame(width, height, Timestamp);
        var header = new RtpRawPacketHeader(0, SynchronizationSource, payloadType);
        await Assert.That(() => RtpRawRedGreenBlue8Encoder.EncodePacket(input, frame, header, firstPixel, output, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.AsSpan().IndexOfAnyExcept((byte)0)).IsEqualTo(-1);
    }

    /// <summary>Checks that a cancelled request leaves the packet buffer untouched.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePacket_PreCancelled_LeavesOutputUntouched()
    {
        var input = new byte[PixelBytes];
        var output = new byte[MinimumPacketLength];
        var token = new CancellationToken(canceled: true);
        var frame = new RtpRawRedGreenBlue8Frame(1, 1, Timestamp);
        var header = new RtpRawPacketHeader(0, SynchronizationSource, PayloadType);
        await Assert.That(() => RtpRawRedGreenBlue8Encoder.EncodePacket(input, frame, header, 0, output, token)).Throws<OperationCanceledException>();
        await Assert.That(output.AsSpan().IndexOfAnyExcept((byte)0)).IsEqualTo(-1);
    }

    /// <summary>Checks that the declared scan-line fragments cover the generated frame exactly at varying packet sizes.</summary>
    /// <param name="cancellationToken">Cancels packet writing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePacket_GeneratedFramesAndMtus_PreserveEveryPixel(CancellationToken cancellationToken)
    {
        const string Seed = "0N0XIzNsQ0O2";
        const int Cases = 96;
        const int MaximumWidth = 79;
        const int MaximumHeight = 37;
        const int MaximumCapacity = 521;
        var frames = Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new RtpRawRedGreenBlue8Frame(width, height, Timestamp));
        var cases = frames.SelectMany(static frame => Gen.Select(
            Gen.Byte.Array[frame.Width * frame.Height * PixelBytes],
            Gen.Int[MinimumPacketLength, MaximumCapacity],
            Gen.UInt,
            (pixels, capacity, sequence) => new PacketizationCase(frame, pixels, capacity, sequence)));

        await cases.SampleAsync(sample => AssertPacketizationAsync(sample, cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Checks the result of parsing a complete generated frame.</summary>
    /// <param name="sample">The generated raster and packet settings.</param>
    /// <param name="cancellationToken">Cancels packet writing.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertPacketizationAsync(PacketizationCase sample, CancellationToken cancellationToken) =>
        await Assert.That(HasExactFrame(sample, cancellationToken)).IsTrue();

    /// <summary>Checks that successive packet headers describe contiguous pieces of the source raster.</summary>
    /// <param name="sample">The generated raster and packet settings.</param>
    /// <param name="cancellationToken">Cancels packet writing.</param>
    /// <returns>Whether the emitted packets match the raster and session settings.</returns>
    private static bool HasExactFrame(PacketizationCase sample, CancellationToken cancellationToken)
    {
        var output = new byte[sample.Capacity];
        var header = new RtpRawPacketHeader(sample.Sequence, SynchronizationSource, PayloadType);
        var totalPixels = sample.Pixels.Length / PixelBytes;
        var pixelOffset = 0;
        while (pixelOffset < totalPixels)
        {
            var result = RtpRawRedGreenBlue8Encoder.EncodePacket(sample.Pixels, sample.Frame, header, pixelOffset, output, cancellationToken);
            var packet = output.AsSpan(0, result.BytesWritten);
            if (result.NextPixelOffset <= pixelOffset || result.IsLastPacket != (result.NextPixelOffset == totalPixels)
                || !RtpRawRedGreenBlue8PacketChecks.MatchesHeader(packet, header, sample.Frame.Timestamp, result.IsLastPacket)
                || RtpRawRedGreenBlue8PacketChecks.ReadPixels(packet, sample.Frame.Width, pixelOffset, sample.Pixels) != result.NextPixelOffset)
            {
                return false;
            }

            pixelOffset = result.NextPixelOffset;
            header = header with { SequenceNumber = unchecked(header.SequenceNumber + 1) };
        }

        return pixelOffset == totalPixels;
    }

    /// <summary>A generated frame and its RTP packing settings.</summary>
    /// <param name="Frame">The frame dimensions and timestamp.</param>
    /// <param name="Pixels">The packed RGB8 pixels.</param>
    /// <param name="Capacity">The maximum RTP packet length.</param>
    /// <param name="Sequence">The first extended sequence number.</param>
    private sealed record PacketizationCase(RtpRawRedGreenBlue8Frame Frame, byte[] Pixels, int Capacity, uint Sequence);
}
