// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Video.MpegVideo;

namespace HyperCodecs.Tests;

/// <summary>Tests how an MPEG elementary video stream is probed, sought and read.</summary>
public sealed class MpegVideoElementaryContainerTests
{
    /// <summary>The side of the pictures.</summary>
    private const int Side = 16;

    /// <summary>The luma of the pictures.</summary>
    private const byte Luma = 120;

    /// <summary>The chroma of the pictures.</summary>
    private const byte Chroma = 130;

    /// <summary>The number of pictures in one sequence.</summary>
    private const int Pictures = 3;

    /// <summary>The frames a second.</summary>
    private const double FramesPerSecond = 25D;

    /// <summary>The bytes that the reported length of a stream exceeds what it holds.</summary>
    private const int Overstatement = 64;

    /// <summary>The count of zero bytes that stand for a stream with no start codes.</summary>
    private const int ZeroBytes = 100_000;

    /// <summary>Checks that a stream that cannot seek is not recognized.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryOpen_StreamThatCannotSeek_GivesNull()
    {
        await using var input = new NonSeekableStream(Sequence(Pictures));
        await Assert.That(MpegVideoElementaryContainer.TryOpen(input)).IsNull();
    }

    /// <summary>Checks that a stream of nothing but zeros is not recognized.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryOpen_OnlyZeros_GivesNull()
    {
        await using var input = new OverstatedLengthStream(new(new byte[ZeroBytes], writable: false), ZeroBytes + Overstatement);
        await Assert.That(MpegVideoElementaryContainer.TryOpen(input)).IsNull();
    }

    /// <summary>Checks that a stream that ends before its last picture does is read as far as it goes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The stream was not recognized.</exception>
    [Test]
    public async Task ReadPacket_StreamEndsEarly_ReturnsFalse()
    {
        var bytes = Sequence(1);
        await using var input = new OverstatedLengthStream(new(bytes, writable: false), bytes.Length + Overstatement);
        using var container = MpegVideoElementaryContainer.TryOpen(input) ?? throw new InvalidOperationException("The stream was not recognized.");
        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsFalse();
        await Assert.That(packet.Length).IsEqualTo(0);
    }

    /// <summary>Checks that seeking goes to the last independent picture at or before the time, in a stream with several sequences.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The stream was not recognized.</exception>
    [Test]
    public async Task Seek_StreamWithSeveralSequences_FindsTheSequenceBeforeTheTime()
    {
        await using var input = new MemoryStream([.. Sequence(Pictures), .. Sequence(Pictures), .. Sequence(Pictures)], writable: false);
        using var container = MpegVideoElementaryContainer.TryOpen(input) ?? throw new InvalidOperationException("The stream was not recognized.");
        var packet = new MediaPacket();
        await Assert.That(container.Seek(TimeSpan.FromSeconds((Pictures + 1) / FramesPerSecond))).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsEqualTo((double)Pictures / FramesPerSecond);
        await Assert.That(container.Seek(TimeSpan.Zero)).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsEqualTo(0D);
    }

    /// <summary>Checks that a stream of fields opens when every field has its pair, and not when a field is alone, repeated or followed by a frame.</summary>
    /// <param name="shape">The shape of the stream.</param>
    /// <param name="opens">Whether the stream is recognized.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(FieldStream.Pair, true)]
    [Arguments(FieldStream.TwoPairs, true)]
    [Arguments(FieldStream.LoneField, false)]
    [Arguments(FieldStream.SameFieldTwice, false)]
    [Arguments(FieldStream.FieldThenFrame, false)]
    [Arguments(FieldStream.FieldThenSequence, false)]
    public async Task TryOpen_FieldStream_OpensOnlyWithCompletePairs(FieldStream shape, bool opens)
    {
        await using var input = new MemoryStream(FieldBytes(shape), writable: false);
        using var container = MpegVideoElementaryContainer.TryOpen(input);
        await Assert.That(container is not null).IsEqualTo(opens);
    }

    /// <summary>Makes the bytes of a field stream.</summary>
    /// <param name="shape">The shape of the stream.</param>
    /// <returns>The bytes.</returns>
    private static byte[] FieldBytes(FieldStream shape)
    {
        var head = MpegVideoFieldStreams.Sequence();
        var top = MpegVideoFieldStreams.Top();
        var bottom = MpegVideoFieldStreams.Bottom();
        var end = MpegVideoFieldStreams.Terminator();
        return shape switch
        {
            FieldStream.Pair => [.. head, .. top, .. bottom, .. end],
            FieldStream.TwoPairs => [.. head, .. top, .. bottom, .. top, .. bottom, .. end],
            FieldStream.LoneField => [.. head, .. top, .. end],
            FieldStream.SameFieldTwice => [.. head, .. top, .. top, .. end],
            FieldStream.FieldThenFrame => [.. head, .. top, .. MpegVideoFieldStreams.Frame(), .. end],
            _ => [.. head, .. top, .. head, .. bottom, .. end],
        };
    }

    /// <summary>Encodes a sequence of pictures.</summary>
    /// <param name="count">The number of pictures.</param>
    /// <returns>The elementary stream.</returns>
    private static byte[] Sequence(int count)
    {
        var frame = new VideoFrame(Side, Side, 0);
        frame.Y.AsSpan().Fill(Luma);
        frame.U.AsSpan().Fill(Chroma);
        frame.V.AsSpan().Fill(Chroma);
        var output = new ArrayBufferWriter<byte>();
        MpegVideoIntraEncoder.Encode(Enumerable.Repeat(frame, count).ToArray(), new(MediaCodec.Mpeg2Video, MpegVideoFrameRate.FramesPerSecond25, 1), output, CancellationToken.None);
        return output.WrittenSpan.ToArray();
    }
}
