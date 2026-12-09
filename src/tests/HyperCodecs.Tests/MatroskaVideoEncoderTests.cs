// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Matroska;

namespace HyperCodecs.Tests;

/// <summary>Checks Matroska video headers, packet round trips and validation before output.</summary>
public sealed partial class MatroskaVideoEncoderTests
{
    /// <summary>The width of the synthetic video track.</summary>
    private const int Width = 160;

    /// <summary>The height of the synthetic video track.</summary>
    private const int Height = 120;

    /// <summary>The default packet duration in milliseconds.</summary>
    private const int FrameMilliseconds = 40;

    /// <summary>The presentation time of a packet beyond the maximum Cluster interval.</summary>
    private const int NextClusterTime = 6_000;

    /// <summary>The number of Clusters expected when time or size requires a split.</summary>
    private const int TwoClusters = 2;

    /// <summary>Checks that finite Clusters carry the original bytes, timestamps and key flags.</summary>
    /// <param name="codec">The codec to multiplex.</param>
    /// <param name="expectedCodec">The codec returned by the reader.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Test]
    [Arguments(MatroskaVideoCodec.H264, MediaCodec.H264)]
    [Arguments(MatroskaVideoCodec.H265, MediaCodec.H265)]
    public async Task Encode_FiniteClusters_DemultiplexesVerbatim(MatroskaVideoCodec codec, MediaCodec expectedCodec, CancellationToken cancellationToken)
    {
        var configuration = Convert.FromHexString("01123456FF");
        MatroskaVideoFrame[] frames =
        [
            new(Convert.FromHexString("00000004651819AA"), TimeSpan.Zero, true),
            new(Convert.FromHexString("0000000141"), TimeSpan.FromMilliseconds(FrameMilliseconds), false),
            new(Convert.FromHexString("000000036542A8"), TimeSpan.FromMilliseconds(NextClusterTime), true),
        ];
        var track = new MatroskaVideoTrack(codec, Width, Height, configuration, TimeSpan.FromMilliseconds(FrameMilliseconds));
        var output = new ArrayBufferWriter<byte>();
        MatroskaVideoEncoder.Encode(track, frames, output, cancellationToken);

        await Assert.That(CountClusters(output.WrittenSpan)).IsEqualTo(TwoClusters);
        await using var stream = new MemoryStream(output.WrittenSpan.ToArray(), writable: false);
        using var container = Open(stream);
        await Assert.That(container.Tracks.Count).IsEqualTo(1);
        var readTrack = container.Tracks[0];
        await Assert.That(readTrack.Codec).IsEqualTo(expectedCodec);
        await Assert.That(readTrack.Width).IsEqualTo(Width);
        await Assert.That(readTrack.Height).IsEqualTo(Height);
        await Assert.That(readTrack.Configuration.Span.SequenceEqual(configuration)).IsTrue();
        await Assert.That(container.Duration).IsEqualTo(TimeSpan.FromMilliseconds(NextClusterTime + FrameMilliseconds));
        await AssertFramesAsync(container, frames);
    }

    /// <summary>Checks the Motion JPEG mapping with a freshly encoded JPEG frame rather than a fixture file.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    /// <exception cref="InvalidOperationException">The video decoder is unavailable.</exception>
    [Test]
    public async Task Encode_MotionJpeg_KeepsDecodableJpeg(CancellationToken cancellationToken)
    {
        const byte Gray = 128;
        const byte Opaque = byte.MaxValue;
        var size = new ImageSize(1, 1);
        byte[] pixels = [Gray, Gray, Gray, Opaque];
        var jpeg = new ArrayBufferWriter<byte>();
        ImageEncoders.Encode(ImageFileFormat.Jpeg, pixels, size, jpeg, cancellationToken);
        var output = new ArrayBufferWriter<byte>();
        var track = new MatroskaVideoTrack(MatroskaVideoCodec.MotionJpeg, size.Width, size.Height, default, TimeSpan.Zero);
        MatroskaVideoEncoder.Encode(track, [new(jpeg.WrittenMemory, TimeSpan.Zero, true)], output, cancellationToken);

        await Assert.That(output.WrittenSpan.IndexOf("V_MJPEG"u8)).IsGreaterThanOrEqualTo(0);
        await using var stream = new MemoryStream(output.WrittenSpan.ToArray(), writable: false);
        using var container = Open(stream);
        var pictureTrack = container.Tracks[0];
        await Assert.That(pictureTrack.Codec).IsEqualTo(MediaCodec.MotionJpeg);
        await Assert.That(VideoDecoders.ReorderDepth(pictureTrack)).IsEqualTo(0);
        using var decoder = VideoDecoders.Create(pictureTrack) ?? throw new InvalidOperationException("The Motion JPEG decoder is unavailable.");
        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        List<VideoFrame> frames = [];
        decoder.Decode(packet, frames);
        await Assert.That(frames.Count).IsEqualTo(1);
        var picture = frames[0];
        await Assert.That(picture.Y).IsEquivalentTo([Gray]);
        await Assert.That(picture.U).IsEquivalentTo([Gray]);
        await Assert.That(picture.V).IsEquivalentTo([Gray]);
        frames.Clear();
        decoder.Recycle(picture);
        decoder.Decode(packet, frames);
        await Assert.That(ReferenceEquals(frames[0], picture)).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsFalse();
    }

    /// <summary>Exercises generated payload lengths, random payload bytes and timestamp spacing across Cluster boundaries.</summary>
    /// <param name="cancellationToken">Cancels sampling and encoding.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Test]
    public async Task Encode_GeneratedPacketLengthsAndTimes_Roundtrips(CancellationToken cancellationToken)
    {
        const int SampleCount = 96;
        const int MaximumPacketLength = 20_000;
        const int MaximumTimestampTicks = (int)(NextClusterTime * TimeSpan.TicksPerMillisecond);
        const string Seed = "0N0XIzNsQ0O2";
        var payloads = Gen.Int[1, MaximumPacketLength].SelectMany(static length => Gen.Byte.Array[length]);
        var packets = Gen.Select(payloads, Gen.Int[0, MaximumTimestampTicks], static (bytes, time) => new MatroskaVideoFrame(bytes, new(time), false));
        await packets.SampleAsync(frame => AssertGeneratedPacketAsync(frame, cancellationToken), seed: Seed, iter: SampleCount, threads: 1);
    }

    /// <summary>Checks that validation of a later packet happens before writing the file header.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Test]
    public async Task Encode_BackwardsTime_LeavesExistingBytesUnchanged(CancellationToken cancellationToken)
    {
        var track = new MatroskaVideoTrack(MatroskaVideoCodec.Vp8, Width, Height, default, TimeSpan.Zero);
        var bytes = new byte[1];
        MatroskaVideoFrame[] frames = [new(bytes, TimeSpan.FromMilliseconds(FrameMilliseconds), true), new(bytes, TimeSpan.Zero, false)];
        var output = new ArrayBufferWriter<byte>();
        output.Write("prefix"u8);

        await Assert.That(() => MatroskaVideoEncoder.Encode(track, frames, output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenSpan.SequenceEqual("prefix"u8)).IsTrue();
    }

    /// <summary>Checks that a large packet can be written in chunks and the Cluster breaks at the size limit.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Test]
    public async Task Encode_PacketsOverClusterSizeLimit_CreatesTwoClusters(CancellationToken cancellationToken)
    {
        const int PacketBytes = 2_500_000;
        const int MetadataBytes = 256;
        var data = new byte[PacketBytes];
        var output = new ArrayBufferWriter<byte>((TwoClusters * PacketBytes) + MetadataBytes);
        var track = new MatroskaVideoTrack(MatroskaVideoCodec.Vp8, Width, Height, default, TimeSpan.Zero);
        MatroskaVideoFrame[] frames = [new(data, TimeSpan.Zero, true), new(data, TimeSpan.FromMilliseconds(FrameMilliseconds), false)];
        MatroskaVideoEncoder.Encode(track, frames, output, cancellationToken);

        await Assert.That(CountClusters(output.WrittenSpan)).IsEqualTo(TwoClusters);
    }

    /// <summary>Checks that AVC and HEVC tracks cannot omit decoder configuration.</summary>
    /// <param name="codec">The codec whose configuration is mandatory.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Test]
    [Arguments(MatroskaVideoCodec.H264)]
    [Arguments(MatroskaVideoCodec.H265)]
    [Arguments(MatroskaVideoCodec.Ffv1)]
    public async Task Encode_RequiredCodecConfigurationMissing_WritesNothing(MatroskaVideoCodec codec, CancellationToken cancellationToken)
    {
        var track = new MatroskaVideoTrack(codec, Width, Height, default, TimeSpan.Zero);
        var output = new ArrayBufferWriter<byte>();
        MatroskaVideoFrame[] frames = [new(new byte[1], TimeSpan.Zero, true)];

        await Assert.That(() => MatroskaVideoEncoder.Encode(track, frames, output, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks that a pre-canceled call does not write even a file prefix.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Test]
    public async Task Encode_PreCanceled_WritesNothing()
    {
        var cancellationToken = new CancellationToken(canceled: true);
        var track = new MatroskaVideoTrack(MatroskaVideoCodec.Vp8, Width, Height, default, TimeSpan.Zero);
        var output = new ArrayBufferWriter<byte>();
        MatroskaVideoFrame[] frames = [new(new byte[1], TimeSpan.Zero, true)];

        await Assert.That(() => MatroskaVideoEncoder.Encode(track, frames, output, cancellationToken)).Throws<OperationCanceledException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Encodes a generated packet with a prefix packet, then checks that both demultiplex unchanged.</summary>
    /// <param name="frame">The generated non-key packet.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    private static async Task AssertGeneratedPacketAsync(MatroskaVideoFrame frame, CancellationToken cancellationToken)
    {
        MatroskaVideoFrame[] frames = [new(frame.Data[..1], TimeSpan.Zero, true), frame];
        var track = new MatroskaVideoTrack(MatroskaVideoCodec.Vp9, Width, Height, default, TimeSpan.Zero);
        var output = new ArrayBufferWriter<byte>();
        MatroskaVideoEncoder.Encode(track, frames, output, cancellationToken);
        await using var stream = new MemoryStream(output.WrittenSpan.ToArray(), writable: false);
        using var container = Open(stream);
        await AssertFramesAsync(container, frames);
    }

    /// <summary>Checks every demultiplexed packet for data, time and random-access flags.</summary>
    /// <param name="container">The document opened at its first packet.</param>
    /// <param name="frames">The expected packet order.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    private static async Task AssertFramesAsync(MatroskaContainer container, MatroskaVideoFrame[] frames)
    {
        var packet = new MediaPacket();
        foreach (var frame in frames)
        {
            await Assert.That(container.ReadPacket(packet)).IsTrue();
            await Assert.That(packet.Track).IsEqualTo(0);
            await Assert.That(packet.IsKey).IsEqualTo(frame.IsKeyFrame);
            var expectedMilliseconds = Math.Round(frame.Timestamp.TotalMilliseconds, MidpointRounding.AwayFromZero);
            await Assert.That(Math.Round(packet.Time * TimeSpan.MillisecondsPerSecond)).IsEqualTo(expectedMilliseconds);
            await Assert.That(packet.Data.SequenceEqual(frame.Data.Span)).IsTrue();
        }

        await Assert.That(container.ReadPacket(packet)).IsFalse();
    }

    /// <summary>Counts the top-level Cluster elements inside the encoded Segment.</summary>
    /// <param name="data">One complete Matroska document.</param>
    /// <returns>The number of Clusters.</returns>
    /// <exception cref="InvalidDataException">The top-level element layout is invalid.</exception>
    private static int CountClusters(ReadOnlySpan<byte> data)
    {
        var position = 0;
        if (!Ebml.Next(data, ref position, data.Length, out var header) || header.Identifier != MatroskaIdentifiers.Header)
        {
            throw new InvalidDataException("The EBML header is not the first element.");
        }

        if (!Ebml.Next(data, ref position, data.Length, out var segment) || segment.Identifier != MatroskaIdentifiers.Segment || position != data.Length)
        {
            throw new InvalidDataException("The document does not have one complete Segment.");
        }

        var count = 0;
        position = segment.Start;
        while (Ebml.Next(data, ref position, segment.End, out var element))
        {
            if (element.Identifier == MatroskaIdentifiers.Cluster)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Reopens a completed Matroska document with the managed reader.</summary>
    /// <param name="stream">The encoded bytes.</param>
    /// <returns>The Matroska container.</returns>
    /// <exception cref="InvalidDataException">The reader could not open the output.</exception>
    private static MatroskaContainer Open(MemoryStream stream) => MatroskaContainer.TryOpen(stream) ?? throw new InvalidDataException("The generated Matroska document did not open.");
}
