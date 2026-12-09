// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Compression.Zstandard;

namespace HyperCodecs.Tests;

/// <summary>Checks how a run of frames is split, skipped and finished.</summary>
public sealed class ZstandardFramesTests
{
    /// <summary>The first skippable frame signature.</summary>
    private const uint SkippableMagic = 0x184D2A50;

    /// <summary>The bytes before the payload of a skippable frame.</summary>
    private const int SkipHeaderBytes = 8;

    /// <summary>The number of stored bytes in each frame.</summary>
    private const int StoredLength = 3;

    /// <summary>The payload of the skippable frame in the check that skips one.</summary>
    private const int SkippedLength = 5;

    /// <summary>Gets the stored bytes of the frames.</summary>
    private static ReadOnlySpan<byte> Stored => "abc"u8;

    /// <summary>Skips a skippable frame and decodes the frame that follows.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the output.</returns>
    [Test]
    public async Task Decode_SkippableFrameBeforeData_ReturnsTheData(CancellationToken cancellationToken)
    {
        byte[] data = [.. SkipFrame(new byte[SkippedLength]), .. DataFrame()];
        var output = new byte[StoredLength];

        ZstandardFrames.Decode(data, output, cancellationToken);

        await Assert.That(output.AsSpan().SequenceEqual(Stored)).IsTrue();
    }

    /// <summary>Decodes two frames in a row into one output.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the output.</returns>
    [Test]
    public async Task Decode_TwoFrames_ReturnsBothInOrder(CancellationToken cancellationToken)
    {
        byte[] data = [.. DataFrame(), .. DataFrame()];
        var output = new byte[StoredLength + StoredLength];

        ZstandardFrames.Decode(data, output, cancellationToken);

        await Assert.That(output.AsSpan().SequenceEqual("abcabc"u8)).IsTrue();
    }

    /// <summary>Rejects input that cannot hold a frame signature.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    public async Task Decode_FewerThanFourBytes_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        byte[] data = [0x28, 0xB5];
        var output = new byte[StoredLength];

        await Assert.That(() => ZstandardFrames.Decode(data, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a signature that is neither a frame nor a skippable frame.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    public async Task Decode_UnknownSignature_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        byte[] data = [1, 2, 3, 4, 5, 6, 7, 8];
        var output = new byte[StoredLength];

        await Assert.That(() => ZstandardFrames.Decode(data, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects frames that leave part of the output unwritten.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    public async Task Decode_OutputLargerThanTheFrames_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var data = DataFrame();
        var output = new byte[StoredLength + 1];

        await Assert.That(() => ZstandardFrames.Decode(data, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a skippable frame that is cut short.</summary>
    /// <param name="payloadLength">The payload length the frame declares.</param>
    /// <param name="keep">The number of bytes of the frame that are kept.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    [Arguments(SkippedLength, SkipHeaderBytes - 1)]
    [Arguments(SkippedLength, SkipHeaderBytes + 1)]
    public async Task Decode_TruncatedSkippableFrame_ThrowsInvalidData(int payloadLength, int keep, CancellationToken cancellationToken)
    {
        var data = SkipFrame(new byte[payloadLength])[..keep];
        var output = Array.Empty<byte>();

        await Assert.That(() => ZstandardFrames.Decode(data, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Builds a frame that holds the stored bytes.</summary>
    /// <returns>The frame.</returns>
    private static byte[] DataFrame() => ZstandardTestFrames.Frame(ZstandardTestFrames.SingleSegmentHeader(StoredLength), ZstandardTestFrames.RawBlock(Stored.ToArray(), true));

    /// <summary>Builds a skippable frame.</summary>
    /// <param name="payload">The bytes to skip.</param>
    /// <returns>The frame.</returns>
    private static byte[] SkipFrame(byte[] payload)
    {
        var frame = new byte[SkipHeaderBytes + payload.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(frame, SkippableMagic);
        BinaryPrimitives.WriteUInt32LittleEndian(frame.AsSpan(sizeof(uint)), (uint)payload.Length);
        payload.CopyTo(frame, SkipHeaderBytes);
        return frame;
    }
}
