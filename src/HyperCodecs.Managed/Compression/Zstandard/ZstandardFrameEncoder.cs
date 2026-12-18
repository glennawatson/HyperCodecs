// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Compression.Zstandard;

/// <summary>Writes dictionary-free Zstandard frames with raw, run-length or compressed blocks.</summary>
public static class ZstandardFrameEncoder
{
    /// <summary>The largest block permitted by RFC 8878.</summary>
    private const int BlockSize = 128 * 1024;

    /// <summary>The minimum number of bytes worth scanning for repeated ranges.</summary>
    private const int MinimumCompressedSource = 12;

    /// <summary>The Zstandard frame magic in little-endian order.</summary>
    private const uint Signature = 0xFD2FB528;

    /// <summary>The single-segment flag and content checksum flag.</summary>
    private const byte FrameFlags = 0x24;

    /// <summary>The additional flag selecting the biased two-byte content length.</summary>
    private const byte TwoByteLengthFlag = 0x40;

    /// <summary>The additional flag selecting a four-byte content length.</summary>
    private const byte FourByteLengthFlag = 0x80;

    /// <summary>The bias of a two-byte frame content length.</summary>
    private const int LengthBias = 256;

    /// <summary>The size of signature plus frame descriptor.</summary>
    private const int FramePrefixSize = sizeof(uint) + 1;

    /// <summary>The size of a block size and mode field.</summary>
    private const int BlockHeaderSize = 3;

    /// <summary>The compressed block's header type bit.</summary>
    private const uint CompressedType = 0x04;

    /// <summary>The run-length block's header type bit.</summary>
    private const uint RunLengthType = 0x02;

    /// <summary>The shift placing the size above the final and type bits.</summary>
    private const int BlockSizeShift = 3;

    /// <summary>Gets the largest block permitted by RFC 8878; the encoder splits its input into blocks of this size.</summary>
    public static int MaximumBlockSize => BlockSize;

    /// <summary>Bounds the compressed frame length even when no block can be compressed.</summary>
    /// <param name="sourceLength">The number of uncompressed bytes.</param>
    /// <returns>The longest possible frame.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The length is negative.</exception>
    public static int MaximumEncodedLength(int sourceLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sourceLength);
        var blocks = Math.Max(1, ((sourceLength - 1) / BlockSize) + 1);
        return checked(FramePrefixSize + GetContentLengthWidth(sourceLength) + (blocks * BlockHeaderSize) + sourceLength + sizeof(uint));
    }

    /// <summary>Writes one complete frame with its content checksum.</summary>
    /// <param name="source">The bytes to encode.</param>
    /// <param name="destination">Space for at least <see cref="MaximumEncodedLength"/> bytes. It must not overlap the source.</param>
    /// <param name="cancellationToken">Cancels encoding between blocks or matches.</param>
    /// <returns>The frame bytes written.</returns>
    /// <exception cref="ArgumentException">The destination is too short or overlaps the source.</exception>
    public static int Encode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        if (destination.Length < MaximumEncodedLength(source.Length) || source.Overlaps(destination))
        {
            throw new ArgumentException("The destination must hold the longest possible frame and must not overlap the source.", nameof(destination));
        }

        ZstandardEncoderWorkspace workspace = default;
        try
        {
            return Encode(source, destination, ref workspace, cancellationToken);
        }
        finally
        {
            workspace.Release();
        }
    }

    /// <summary>Writes one complete frame with its optional integrity check enabled.</summary>
    /// <param name="source">The source bytes to encode.</param>
    /// <param name="destination">Space for the maximum encoded frame size.</param>
    /// <param name="workspace">The operation's reusable match-finding buffers.</param>
    /// <param name="token">Cancels encoding between blocks or matches.</param>
    /// <returns>The actual number of frame bytes written.</returns>
    internal static int Encode(ReadOnlySpan<byte> source, Span<byte> destination, scoped ref ZstandardEncoderWorkspace workspace, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var header = WriteFrameHeader(destination, source.Length);
        var data = source;
        var written = header;
        do
        {
            token.ThrowIfCancellationRequested();
            var blockLength = Math.Min(data.Length, BlockSize);
            written += WriteBlock(data[..blockLength], destination[written..], data.Length == blockLength, ref workspace, token);
            data = data[blockLength..];
        }
        while (!data.IsEmpty);

        BinaryPrimitives.WriteUInt32LittleEndian(destination[written..], ZstandardChecksum.LowBits(source, token));
        return written + sizeof(uint);
    }

    /// <summary>Selects the smallest legal content length field for a single-segment frame.</summary>
    /// <param name="length">The uncompressed frame length.</param>
    /// <returns>The number of bytes in the content length field.</returns>
    private static int GetContentLengthWidth(int length) => length switch
    {
        <= byte.MaxValue => 1,
        <= ushort.MaxValue + LengthBias => sizeof(ushort),
        _ => sizeof(uint),
    };

    /// <summary>Writes the magic, descriptor and exact content size of a dictionary-free frame.</summary>
    /// <param name="destination">The start of the frame output.</param>
    /// <param name="length">The uncompressed length of the frame.</param>
    /// <returns>The byte count before the first block.</returns>
    private static int WriteFrameHeader(Span<byte> destination, int length)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(destination, Signature);
        var width = GetContentLengthWidth(length);
        switch (width)
        {
            case 1:
            {
                destination[sizeof(uint)] = FrameFlags;
                destination[FramePrefixSize] = (byte)length;
                break;
            }

            case sizeof(ushort):
            {
                destination[sizeof(uint)] = FrameFlags | TwoByteLengthFlag;
                BinaryPrimitives.WriteUInt16LittleEndian(destination[FramePrefixSize..], (ushort)(length - LengthBias));
                break;
            }

            default:
            {
                destination[sizeof(uint)] = FrameFlags | FourByteLengthFlag;
                BinaryPrimitives.WriteUInt32LittleEndian(destination[FramePrefixSize..], (uint)length);
                break;
            }
        }

        return FramePrefixSize + width;
    }

    /// <summary>Writes the smallest successful representation of a block.</summary>
    /// <param name="source">The uncompressed bytes in this block.</param>
    /// <param name="destination">The available frame output beginning at the block header.</param>
    /// <param name="isFinal">Whether this is the last block of the frame.</param>
    /// <param name="workspace">The reusable match-finding buffers.</param>
    /// <param name="token">Cancels block compression.</param>
    /// <returns>The number of header and body bytes written.</returns>
    private static int WriteBlock(ReadOnlySpan<byte> source, Span<byte> destination, bool isFinal, scoped ref ZstandardEncoderWorkspace workspace, CancellationToken token)
    {
        var finalFlag = isFinal ? 1U : 0U;
        if (source.Length > 1 && !source.ContainsAnyExcept(source[0]))
        {
            WriteBlockHeader(destination, source.Length, finalFlag | RunLengthType);
            destination[BlockHeaderSize] = source[0];
            return BlockHeaderSize + 1;
        }

        if (source.Length >= MinimumCompressedSource)
        {
            var candidate = destination.Slice(BlockHeaderSize, source.Length - 1);
            var size = workspace.WriteBlock(source, candidate, token);
            if (size > 0)
            {
                WriteBlockHeader(destination, size, finalFlag | CompressedType);
                return BlockHeaderSize + size;
            }
        }

        WriteBlockHeader(destination, source.Length, finalFlag);
        source.CopyTo(destination[BlockHeaderSize..]);
        return BlockHeaderSize + source.Length;
    }

    /// <summary>Writes the little-endian 24-bit block header.</summary>
    /// <param name="destination">The block's output.</param>
    /// <param name="size">The packed or expanded size field, according to the type.</param>
    /// <param name="flags">The block type and whether the block ends the frame.</param>
    private static void WriteBlockHeader(Span<byte> destination, int size, uint flags)
    {
        const int UpperByteShift = 16;
        var header = ((uint)size << BlockSizeShift) | flags;
        BinaryPrimitives.WriteUInt16LittleEndian(destination, (ushort)header);
        destination[sizeof(ushort)] = (byte)(header >> UpperByteShift);
    }
}
