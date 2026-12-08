// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Compression.Zstandard;

namespace HyperCodecs.Tests;

/// <summary>Checks the frame header and block reader on every header shape and every damaged frame.</summary>
public sealed class ZstandardFrameDecoderTests
{
    /// <summary>The frame descriptor bit that is reserved.</summary>
    private const byte ReservedFlag = 0x08;

    /// <summary>The frame descriptor bit that adds a content checksum.</summary>
    private const byte ChecksumFlag = 0x04;

    /// <summary>The frame descriptor bits that select an eight-byte content size.</summary>
    private const byte EightByteSize = 0xC0;

    /// <summary>The number of bytes in the longest dictionary identifier.</summary>
    private const int LongestDictionaryId = 4;

    /// <summary>The bytes in an eight-byte content size.</summary>
    private const int EightBytes = 8;

    /// <summary>The number of stored bytes in most frames.</summary>
    private const int StoredLength = 3;

    /// <summary>Gets the stored bytes used by most frames.</summary>
    private static ReadOnlySpan<byte> Stored => "abc"u8;

    /// <summary>Decodes a frame with a stored block.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the output.</returns>
    [Test]
    public async Task Decode_StoredBlock_ReturnsTheBytes(CancellationToken cancellationToken)
    {
        var frame = ZstandardTestFrames.Frame(ZstandardTestFrames.SingleSegmentHeader(StoredLength), ZstandardTestFrames.RawBlock(Stored.ToArray(), true));
        var output = new byte[StoredLength];

        ZstandardFrames.Decode(frame, output, cancellationToken);

        await Assert.That(output.AsSpan().SequenceEqual(Stored)).IsTrue();
    }

    /// <summary>Decodes a stored block that follows a compressed block, which the decoder reads with its entropy tables ready.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the output.</returns>
    [Test]
    public async Task Decode_StoredBlockAfterCompressedBlock_ReturnsBothBlocks(CancellationToken cancellationToken)
    {
        var frame = ZstandardTestFrames.Frame(
            ZstandardTestFrames.SingleSegmentHeader(StoredLength + StoredLength),
            ZstandardTestFrames.LiteralsOnlyBlock(Stored.ToArray(), false),
            ZstandardTestFrames.RawBlock(Stored.ToArray(), true));
        var output = new byte[StoredLength + StoredLength];

        ZstandardFrames.Decode(frame, output, cancellationToken);

        await Assert.That(output.AsSpan().SequenceEqual("abcabc"u8)).IsTrue();
    }

    /// <summary>Accepts a dictionary identifier of every width when it is zero.</summary>
    /// <param name="flag">The two-bit dictionary identifier size flag.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the output.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task Decode_ZeroDictionaryId_ReturnsTheBytes(int flag, CancellationToken cancellationToken)
    {
        var width = flag == LongestDictionaryId - 1 ? LongestDictionaryId : flag;
        byte[] header = [(byte)(ZstandardTestFrames.SingleSegment | flag), .. new byte[width], StoredLength];
        var frame = ZstandardTestFrames.Frame(header, ZstandardTestFrames.RawBlock(Stored.ToArray(), true));
        var output = new byte[StoredLength];

        ZstandardFrames.Decode(frame, output, cancellationToken);

        await Assert.That(output.AsSpan().SequenceEqual(Stored)).IsTrue();
    }

    /// <summary>Refuses a frame that needs a dictionary.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    public async Task Decode_NonZeroDictionaryId_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        byte[] header = [ZstandardTestFrames.SingleSegment | 1, 1, StoredLength];
        var frame = ZstandardTestFrames.Frame(header, ZstandardTestFrames.RawBlock(Stored.ToArray(), true));
        var output = new byte[StoredLength];

        await Assert.That(() => ZstandardFrames.Decode(frame, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Reads an eight-byte content size.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the output.</returns>
    [Test]
    public async Task Decode_EightByteContentSize_ReturnsTheBytes(CancellationToken cancellationToken)
    {
        byte[] header = [ZstandardTestFrames.SingleSegment | EightByteSize, StoredLength, .. new byte[EightBytes - 1]];
        var frame = ZstandardTestFrames.Frame(header, ZstandardTestFrames.RawBlock(Stored.ToArray(), true));
        var output = new byte[StoredLength];

        ZstandardFrames.Decode(frame, output, cancellationToken);

        await Assert.That(output.AsSpan().SequenceEqual(Stored)).IsTrue();
    }

    /// <summary>Rejects damaged headers, blocks and trailers.</summary>
    /// <param name="damage">The kind of damage.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    [Arguments(FrameDamage.ReservedFlag)]
    [Arguments(FrameDamage.ReservedBlockType)]
    [Arguments(FrameDamage.BlockLargerThanWindow)]
    [Arguments(FrameDamage.ContentSizeMismatch)]
    [Arguments(FrameDamage.WrongChecksum)]
    [Arguments(FrameDamage.MissingChecksum)]
    [Arguments(FrameDamage.TruncatedHeader)]
    [Arguments(FrameDamage.TruncatedBlock)]
    public async Task Decode_DamagedFrame_ThrowsInvalidData(FrameDamage damage, CancellationToken cancellationToken)
    {
        var frame = DamagedFrame(damage);
        var output = new byte[StoredLength];

        await Assert.That(() => ZstandardFrames.Decode(frame, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a stored block that is larger than the space left for it.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    public async Task Decode_StoredBlockLargerThanOutput_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var frame = ZstandardTestFrames.Frame(ZstandardTestFrames.SingleSegmentHeader(StoredLength), ZstandardTestFrames.RawBlock(Stored.ToArray(), true));
        var output = new byte[StoredLength - 1];

        await Assert.That(() => ZstandardFrames.Decode(frame, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Builds a frame with one fault.</summary>
    /// <param name="damage">The fault.</param>
    /// <returns>The frame.</returns>
    private static byte[] DamagedFrame(FrameDamage damage)
    {
        var block = ZstandardTestFrames.RawBlock(Stored.ToArray(), true);
        return damage switch
        {
            FrameDamage.ReservedFlag => ZstandardTestFrames.Frame([ZstandardTestFrames.SingleSegment | ReservedFlag, StoredLength], block),
            FrameDamage.ReservedBlockType => ZstandardTestFrames.Frame(ZstandardTestFrames.SingleSegmentHeader(StoredLength), ZstandardTestFrames.Block(ZstandardTestFrames.ReservedType, true, 0, [])),
            FrameDamage.BlockLargerThanWindow => ZstandardTestFrames.Frame(ZstandardTestFrames.SingleSegmentHeader(StoredLength - 1), block),
            FrameDamage.ContentSizeMismatch => ZstandardTestFrames.Frame(ZstandardTestFrames.SingleSegmentHeader(StoredLength + 1), block),
            FrameDamage.WrongChecksum => ZstandardTestFrames.Frame([ZstandardTestFrames.SingleSegment | ChecksumFlag, StoredLength], block, [0x01, 0x02, 0x03, 0x04]),
            FrameDamage.MissingChecksum => ZstandardTestFrames.Frame([ZstandardTestFrames.SingleSegment | ChecksumFlag, StoredLength], block),
            FrameDamage.TruncatedHeader => ZstandardTestFrames.Frame([ZstandardTestFrames.SingleSegment]),
            _ => ZstandardTestFrames.Frame(ZstandardTestFrames.SingleSegmentHeader(StoredLength), block[..^1]),
        };
    }
}
