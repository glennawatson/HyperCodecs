// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Containers;
using HyperCodecs.Containers.MpegTs;
using HyperCodecs.Video.MpegVideo;

namespace HyperCodecs.Tests;

/// <summary>Checks MPEG program playback through the public container factory.</summary>
public sealed class MpegProgramContainerTests
{
    /// <summary>The size of the PES start code and length fields.</summary>
    private const int PacketPrefix = MpegPesPayloadHeaders.PacketPrefixLength;

    /// <summary>The duration of one picture at 25 frames per second.</summary>
    private const double FrameDuration = 0.04;

    /// <summary>The second presentation time, separated from the first by a gap.</summary>
    private const double SecondTime = 0.12;

    /// <summary>Checks that a split picture code survives framing and that explicit timestamps survive clock wrap.</summary>
    /// <param name="cancellationToken">Cancels encoding of the source pictures.</param>
    /// <returns>The container's codec, packets, times, and seek assertions.</returns>
    /// <exception cref="InvalidDataException">The constructed program cannot be opened.</exception>
    [Test]
    public async Task ReadPacket_SplitPictureAndClockWrap_PreservesBytesAndTimestampGap(CancellationToken cancellationToken)
    {
        var picture = new VideoFrame(1, 1, 0);
        var elementary = new ArrayBufferWriter<byte>();
        MpegVideoIntraEncoder.Encode([picture, picture], new(MediaCodec.Mpeg2Video, MpegVideoFrameRate.Fps25, 1), elementary, cancellationToken);
        var bytes = elementary.WrittenMemory;
        var program = CreateProgram(bytes.Span, out var secondPicture);
        await using var stream = new MemoryStream(program.WrittenSpan.ToArray(), false);
        using var container = MediaContainers.Open(stream) ?? throw new InvalidDataException("The MPEG program did not open.");
        await Assert.That(container.Tracks[0].Codec).IsEqualTo(MediaCodec.Mpeg2Video);
        await Assert.That(container.Duration).IsEqualTo(TimeSpan.FromSeconds(SecondTime + FrameDuration));

        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Data.SequenceEqual(bytes.Span[..secondPicture])).IsTrue();
        await Assert.That(packet.Time).IsEqualTo(0.0);
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Data.SequenceEqual(bytes.Span[secondPicture..])).IsTrue();
        await Assert.That(packet.Time).IsEqualTo(SecondTime);
        await Assert.That(container.ReadPacket(packet)).IsFalse();
        await Assert.That(container.Seek(TimeSpan.Zero)).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.IsKey).IsTrue();
    }

    /// <summary>Splits one picture marker between packets and advances the 90 kHz clock across wraparound.</summary>
    /// <param name="video">The encoded two-picture elementary stream.</param>
    /// <param name="secondPicture">The second picture start before multiplexing.</param>
    /// <returns>The complete program stream.</returns>
    private static ArrayBufferWriter<byte> CreateProgram(ReadOnlySpan<byte> video, out int secondPicture)
    {
        const int ClockFrequency = MpegPesPayloadHeaders.ClockFrequency;
        const long FirstTimestamp = MpegPesPayloadHeaders.ClockPeriod - (long)(ClockFrequency * FrameDuration);
        const long SecondTimestamp = FirstTimestamp + (long)(ClockFrequency * SecondTime);
        const int SplitPrefixBytes = 2;
        ReadOnlySpan<byte> pictureMarker = [0, 0, 1, 0];
        var firstPicture = video.IndexOf(pictureMarker);
        var split = firstPicture + SplitPrefixBytes;
        var afterMarker = firstPicture + pictureMarker.Length;
        secondPicture = afterMarker + video[afterMarker..].IndexOf(pictureMarker);
        var output = new ArrayBufferWriter<byte>();
        output.Write<byte>([0, 0, 1, 0xBA, 0x44, 0, 0x04, 0, 0x04, 0x01, 0x86, 0x66, 0xCF, 0xF8]);
        WriteTimestamped(output, video[..split], FirstTimestamp);
        output.Write<byte>([0, 0, 1, 0xBE, 0, 0x04, 0, 0, 1, 0xBA]);
        WriteContinuation(output, video[split..secondPicture]);
        WriteTimestamped(output, video[secondPicture..], SecondTimestamp);
        output.Write<byte>([0, 0, 1, 0xB9]);
        return output;
    }

    /// <summary>Writes one video packet with a presentation timestamp and no separate decoding timestamp.</summary>
    /// <param name="output">The growing program stream.</param>
    /// <param name="payload">The elementary bytes of the packet.</param>
    /// <param name="timestamp">The presentation clock for the first picture starting here.</param>
    private static void WriteTimestamped(ArrayBufferWriter<byte> output, ReadOnlySpan<byte> payload, long timestamp)
    {
        var timing = new MpegTsAvcTiming(timestamp, timestamp, 0);
        var headerSize = MpegTsPes.HeaderSize(timing);
        MpegTsPes.WriteHeader(output.GetSpan(headerSize), payload.Length, timing);
        output.Advance(headerSize);
        output.Write(payload);
    }

    /// <summary>Writes a video packet that continues an already-started picture.</summary>
    /// <param name="output">The growing program stream.</param>
    /// <param name="payload">The elementary bytes of the continuation.</param>
    private static void WriteContinuation(ArrayBufferWriter<byte> output, ReadOnlySpan<byte> payload)
    {
        ReadOnlySpan<byte> header = [0, 0, 1, 0xE0, 0, 0, 0x80, 0, 0];
        var destination = output.GetSpan(header.Length);
        header.CopyTo(destination);
        BinaryPrimitives.WriteUInt16BigEndian(destination[sizeof(uint)..], (ushort)(header.Length - PacketPrefix + payload.Length));
        output.Advance(header.Length);
        output.Write(payload);
    }
}
