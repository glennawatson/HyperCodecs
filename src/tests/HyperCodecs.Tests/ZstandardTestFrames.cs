// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Builds Zstandard frames, blocks and block sections byte by byte, so a test can write what an encoder would not.</summary>
internal static class ZstandardTestFrames
{
    /// <summary>The frame descriptor of a single segment frame with a one-byte content size and no checksum.</summary>
    internal const byte SingleSegment = 0x20;

    /// <summary>The block type of stored bytes.</summary>
    internal const int RawType = 0;

    /// <summary>The block type of one repeated byte.</summary>
    internal const int RunType = 1;

    /// <summary>The block type of entropy coded data.</summary>
    internal const int CompressedType = 2;

    /// <summary>The block type that is not defined.</summary>
    internal const int ReservedType = 3;

    /// <summary>The sequence section header byte that gives every table the run-length mode.</summary>
    internal const byte RunLengthModes = 0x54;

    /// <summary>The size of a block header.</summary>
    private const int BlockHeaderBytes = 3;

    /// <summary>The shift that places the size above the type and last-block bit.</summary>
    private const int SizeShift = 3;

    /// <summary>The shift that places the type above the last-block bit.</summary>
    private const int TypeShift = 1;

    /// <summary>The bits of a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The shift of the literal count in a one-byte literals header.</summary>
    private const int ShortLiteralShift = 3;

    /// <summary>Gets the Zstandard frame signature.</summary>
    private static ReadOnlySpan<byte> Magic => [0x28, 0xB5, 0x2F, 0xFD];

    /// <summary>Joins the signature, a header and blocks into one frame.</summary>
    /// <param name="header">The frame descriptor and everything up to the first block.</param>
    /// <param name="blocks">The blocks.</param>
    /// <returns>The frame.</returns>
    internal static byte[] Frame(byte[] header, params byte[][] blocks)
    {
        var frame = new List<byte>(Magic.ToArray());
        frame.AddRange(header);
        foreach (var block in blocks)
        {
            frame.AddRange(block);
        }

        return [.. frame];
    }

    /// <summary>Gives the header of a single segment frame that declares its content size in one byte.</summary>
    /// <param name="contentSize">The size, up to 255.</param>
    /// <returns>The header.</returns>
    internal static byte[] SingleSegmentHeader(byte contentSize) => [SingleSegment, contentSize];

    /// <summary>Writes one block.</summary>
    /// <param name="type">The block type.</param>
    /// <param name="isLast">Whether this ends the frame.</param>
    /// <param name="size">The size field: the stored size, or the repeat count of a run block.</param>
    /// <param name="payload">The bytes after the block header.</param>
    /// <returns>The block.</returns>
    internal static byte[] Block(int type, bool isLast, int size, byte[] payload)
    {
        var header = (size << SizeShift) | (type << TypeShift) | (isLast ? 1 : 0);
        var block = new byte[BlockHeaderBytes + payload.Length];
        for (var index = 0; index < BlockHeaderBytes; index++)
        {
            block[index] = (byte)(header >> (index * ByteBits));
        }

        payload.CopyTo(block, BlockHeaderBytes);
        return block;
    }

    /// <summary>Writes a stored block.</summary>
    /// <param name="data">The bytes.</param>
    /// <param name="isLast">Whether this ends the frame.</param>
    /// <returns>The block.</returns>
    internal static byte[] RawBlock(byte[] data, bool isLast) => Block(RawType, isLast, data.Length, data);

    /// <summary>Writes an entropy coded block.</summary>
    /// <param name="payload">The literals section and sequences section.</param>
    /// <param name="isLast">Whether this ends the frame.</param>
    /// <returns>The block.</returns>
    internal static byte[] CompressedBlock(byte[] payload, bool isLast) => Block(CompressedType, isLast, payload.Length, payload);

    /// <summary>Writes a literals section of stored bytes with a one-byte header.</summary>
    /// <param name="literals">Fewer than 32 bytes.</param>
    /// <returns>The section.</returns>
    internal static byte[] RawLiterals(byte[] literals) => [(byte)(literals.Length << ShortLiteralShift), .. literals];

    /// <summary>Writes a literals section of one repeated byte with a one-byte header.</summary>
    /// <param name="count">Fewer than 32.</param>
    /// <param name="value">The byte.</param>
    /// <returns>The section.</returns>
    internal static byte[] RunLiterals(int count, byte value) => [(byte)((count << ShortLiteralShift) | 1), value];

    /// <summary>Writes a compressed block of stored literals and no sequences.</summary>
    /// <param name="literals">Fewer than 32 bytes.</param>
    /// <param name="isLast">Whether this ends the frame.</param>
    /// <returns>The block.</returns>
    internal static byte[] LiteralsOnlyBlock(byte[] literals, bool isLast) => CompressedBlock([.. RawLiterals(literals), 0], isLast);

    /// <summary>Writes the payload of a compressed block whose three sequence tables use the run-length mode, so each sequence is only its extra bits.</summary>
    /// <param name="literals">The literals section.</param>
    /// <param name="count">The number of sequences, below 128.</param>
    /// <param name="literalSymbol">The literal length code every sequence uses.</param>
    /// <param name="offsetSymbol">The offset code every sequence uses.</param>
    /// <param name="matchSymbol">The match length code every sequence uses.</param>
    /// <param name="stream">The backward bitstream of extra bits.</param>
    /// <returns>The section.</returns>
    internal static byte[] CompressedPayload(byte[] literals, int count, byte literalSymbol, byte offsetSymbol, byte matchSymbol, byte[] stream) =>
        [.. literals, (byte)count, RunLengthModes, literalSymbol, offsetSymbol, matchSymbol, .. stream];
}
