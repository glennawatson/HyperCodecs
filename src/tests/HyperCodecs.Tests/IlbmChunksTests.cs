// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks that ILBM files with missing, misplaced or malformed chunks are rejected.</summary>
public sealed class IlbmChunksTests
{
    /// <summary>The bytes of a FORM header, including the subtype.</summary>
    private const int FormHeaderBytes = 12;

    /// <summary>The width of the test bitmaps.</summary>
    private const int Width = 2;

    /// <summary>The width of a bitmap whose compressed row does not fit the stack buffer.</summary>
    private const int WideWidth = 4100;

    /// <summary>The number of encoded run pairs that fill one wide row.</summary>
    private const int WideRuns = 4;

    /// <summary>Gets a valid bitmap header for a two-pixel row of one plane.</summary>
    private static byte[] Header => CreateHeader(Width, planes: 1, mask: 0, compression: 0);

    /// <summary>Rejects a FORM with no BODY or with a BODY that comes before the bitmap header.</summary>
    /// <param name="bodyFirst">Whether the BODY is the only chunk.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task GetSize_MissingOrMisplacedBody_Throws(bool bodyFirst, CancellationToken cancellationToken)
    {
        var source = bodyFirst
            ? CreateForm(Chunk("BODY"u8, [0x00, 0x00]))
            : CreateForm(Chunk("BMHD"u8, Header));
        await Assert.That(() => ImageDecoders.GetSize(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects colour maps and display modes whose payload has the wrong size.</summary>
    /// <param name="type">The chunk type.</param>
    /// <param name="length">The payload length.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("CMAP", 0x04)]
    [Arguments("CAMG", 0x03)]
    public async Task Decode_PropertyWithWrongSize_Throws(string type, int length, CancellationToken cancellationToken)
    {
        var source = CreateForm(Chunk("BMHD"u8, Header), Chunk(System.Text.Encoding.ASCII.GetBytes(type), new byte[length]), Chunk("BODY"u8, [0x00, 0x00]));
        var output = new byte[new ImageSize(Width, 1).RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a bitmap header of the wrong size and chunks that run beyond the FORM.</summary>
    /// <param name="case">The malformation to build.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(0x02)]
    [Arguments(0x03)]
    public async Task GetSize_MalformedStructure_Throws(int @case, CancellationToken cancellationToken)
    {
        var source = @case switch
        {
            0 => CreateForm(Chunk("BMHD"u8, new byte[0x0A]), Chunk("BODY"u8, [0x00, 0x00])),
            1 => CreateForm(Chunk("BMHD"u8, Header), [0x01, 0x02, 0x03, 0x04]),
            0x02 => CreateShortForm(),
            _ => CreateOverrun(),
        };
        await Assert.That(() => ImageDecoders.GetSize(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects compression or masking methods that have no decoder.</summary>
    /// <param name="mask">The masking technique.</param>
    /// <param name="compression">The compression method.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 0x02)]
    [Arguments(0x04, 0)]
    public async Task Decode_UnsupportedEncoding_Throws(int mask, int compression, CancellationToken cancellationToken)
    {
        var source = CreateForm(Chunk("BMHD"u8, CreateHeader(Width, 1, mask, compression)), Chunk("BODY"u8, [0x00, 0x00]));
        var output = new byte[new ImageSize(Width, 1).RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(source, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects plane counts and display flags that select no colour mode.</summary>
    /// <param name="planes">The number of colour planes.</param>
    /// <param name="mode">The display mode flags.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(5, 0x800U)]
    [Arguments(5, 0x80U)]
    [Arguments(0x11, 0U)]
    [Arguments(0, 0U)]
    [Arguments(6, 0x880U)]
    [Arguments(0x18, 0x800U)]
    public async Task Decode_UnsupportedColorMode_Throws(int planes, uint mode, CancellationToken cancellationToken)
    {
        var modeChunk = new byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(modeChunk, mode);
        var source = CreateForm(Chunk("BMHD"u8, CreateHeader(Width, planes, 0, 0)), Chunk("CAMG"u8, modeChunk), Chunk("BODY"u8, new byte[(planes + 1) * sizeof(ushort)]));
        var output = new byte[new ImageSize(Width, 1).RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(source, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects an uncompressed BODY that does not hold exactly the planes of the bitmap.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_UncompressedBodyOfWrongLength_Throws(CancellationToken cancellationToken)
    {
        var source = CreateForm(Chunk("BMHD"u8, Header), Chunk("BODY"u8, [0x00, 0x00, 0x00, 0x00]));
        var output = new byte[new ImageSize(Width, 1).RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a compressed BODY that ends before its first control byte.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_CompressedBodyWithoutControlByte_Throws(CancellationToken cancellationToken)
    {
        var source = CreateForm(Chunk("BMHD"u8, CreateHeader(Width, 1, 0, 1)), Chunk("BODY"u8, []));
        var output = new byte[new ImageSize(Width, 1).RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Ignores trailing no-operation bytes but rejects trailing runs after the last plane.</summary>
    /// <param name="trailing">The control byte after the last plane.</param>
    /// <param name="valid">Whether the file is accepted.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((byte)0x80, true)]
    [Arguments((byte)0x05, false)]
    public async Task Decode_BytesAfterLastPlane_AcceptsOnlyNoOperations(byte trailing, bool valid, CancellationToken cancellationToken)
    {
        var source = CreateForm(Chunk("BMHD"u8, CreateHeader(Width, 1, 0, 1)), Chunk("BODY"u8, [0x01, 0x00, 0x00, trailing]));
        var output = new byte[new ImageSize(Width, 1).RedGreenBlueAlphaByteCount];
        if (valid)
        {
            await Assert.That(ImageDecoders.Decode(source, output, cancellationToken)).IsEqualTo(new(Width, 1));
        }
        else
        {
            await Assert.That(() => ImageDecoders.Decode(source, output, cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Decodes a compressed row that is too wide for the stack buffer.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_CompressedWideRow_UsesPooledBuffer(CancellationToken cancellationToken)
    {
        var body = new List<byte>();
        for (var run = 0; run < WideRuns; run++)
        {
            body.AddRange([0x81, 0x00]);
        }

        body.AddRange([0xFF, 0x00]);
        var source = CreateForm(Chunk("BMHD"u8, CreateHeader(WideWidth, 1, 0, 1)), Chunk("BODY"u8, body.ToArray()));
        var output = new byte[new ImageSize(WideWidth, 1).RedGreenBlueAlphaByteCount];
        await Assert.That(ImageDecoders.Decode(source, output, cancellationToken)).IsEqualTo(new(WideWidth, 1));
    }

    /// <summary>Skips a chunk it does not use.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_UnusedChunk_IsSkipped(CancellationToken cancellationToken)
    {
        var source = CreateForm(Chunk("BMHD"u8, Header), Chunk("ANNO"u8, [0x41, 0x42]), Chunk("BODY"u8, [0x00, 0x00]));
        var output = new byte[new ImageSize(Width, 1).RedGreenBlueAlphaByteCount];
        await Assert.That(ImageDecoders.Decode(source, output, cancellationToken)).IsEqualTo(new(Width, 1));
    }

    /// <summary>Builds a bitmap header for a one-row bitmap.</summary>
    /// <param name="width">The width.</param>
    /// <param name="planes">The number of colour planes.</param>
    /// <param name="mask">The masking technique.</param>
    /// <param name="compression">The compression method.</param>
    /// <returns>The BMHD payload.</returns>
    private static byte[] CreateHeader(int width, int planes, int mask, int compression)
    {
        var header = new byte[0x14];
        BinaryPrimitives.WriteUInt16BigEndian(header, (ushort)width);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(0x02), 1);
        header[0x08] = (byte)planes;
        header[0x09] = (byte)mask;
        header[0x0A] = (byte)compression;
        header[0x0E] = 1;
        header[0x0F] = 1;
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(0x10), (ushort)width);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(0x12), 1);
        return header;
    }

    /// <summary>Encodes one chunk with even-byte padding.</summary>
    /// <param name="type">The four-byte chunk type.</param>
    /// <param name="payload">The chunk contents.</param>
    /// <returns>The chunk bytes.</returns>
    private static byte[] Chunk(ReadOnlySpan<byte> type, ReadOnlySpan<byte> payload)
    {
        var chunk = new byte[0x08 + payload.Length + (payload.Length & 1)];
        type.CopyTo(chunk);
        BinaryPrimitives.WriteInt32BigEndian(chunk.AsSpan(sizeof(uint)), payload.Length);
        payload.CopyTo(chunk.AsSpan(0x08));
        return chunk;
    }

    /// <summary>Wraps chunks in an ILBM FORM.</summary>
    /// <param name="chunks">The encoded chunks and any trailing bytes.</param>
    /// <returns>The FORM.</returns>
    private static byte[] CreateForm(params byte[][] chunks)
    {
        var length = FormHeaderBytes;
        foreach (var chunk in chunks)
        {
            length += chunk.Length;
        }

        var form = new byte[length];
        "FORM"u8.CopyTo(form);
        BinaryPrimitives.WriteInt32BigEndian(form.AsSpan(sizeof(uint)), length - 0x08);
        "ILBM"u8.CopyTo(form.AsSpan(0x08));
        var offset = FormHeaderBytes;
        foreach (var chunk in chunks)
        {
            chunk.CopyTo(form, offset);
            offset += chunk.Length;
        }

        return form;
    }

    /// <summary>Builds a FORM whose BODY declares more bytes than the FORM holds.</summary>
    /// <returns>The FORM.</returns>
    private static byte[] CreateOverrun()
    {
        var form = CreateForm(Chunk("BMHD"u8, Header), Chunk("BODY"u8, [0x00, 0x00]));
        BinaryPrimitives.WriteInt32BigEndian(form.AsSpan(FormHeaderBytes + 0x08 + Header.Length + sizeof(uint)), 0x100);
        return form;
    }

    /// <summary>Builds a FORM whose declared length is shorter than its subtype.</summary>
    /// <returns>The FORM.</returns>
    private static byte[] CreateShortForm()
    {
        var form = CreateForm(Chunk("BMHD"u8, Header), Chunk("BODY"u8, [0x00, 0x00]));
        BinaryPrimitives.WriteInt32BigEndian(form.AsSpan(sizeof(uint)), 0x02);
        return form;
    }
}
