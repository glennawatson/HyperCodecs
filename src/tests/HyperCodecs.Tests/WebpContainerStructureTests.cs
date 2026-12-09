// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Text;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks WebP containers with missing, misplaced or malformed chunks.</summary>
public sealed class WebpContainerStructureTests
{
    /// <summary>The name of a small lossless reference file whose image chunk the builders reuse.</summary>
    private const string ImageFile = "ll-checker";

    /// <summary>The size of the buffer that receives decoded frames.</summary>
    private const int OutputBytes = 0x10000;

    /// <summary>The bytes of a chunk header.</summary>
    private const int WebpHeaderBytes = sizeof(uint) * 2;

    /// <summary>The bytes of the form header and the form type.</summary>
    private const int FormBytes = 12;

    /// <summary>The fixed bytes of a frame header in an animation.</summary>
    private const int FrameHeaderBytes = 16;

    /// <summary>The animation flag of the extended header.</summary>
    private const byte AnimatedFlag = 0x02;

    /// <summary>The chunk code of the extended header.</summary>
    private const string Extended = "VP8X";

    /// <summary>The chunk code of the lossless image.</summary>
    private const string Lossless = "VP8L";

    /// <summary>The chunk code of the lossy image.</summary>
    private const string Lossy = "VP8 ";

    /// <summary>The chunk code of the alpha plane.</summary>
    private const string AlphaPlane = "ALPH";

    /// <summary>The chunk code of the animation controls.</summary>
    private const string Animation = "ANIM";

    /// <summary>The chunk code of an animation frame.</summary>
    private const string Frame = "ANMF";

    /// <summary>The chunk code of Exif metadata.</summary>
    private const string Exif = "EXIF";

    /// <summary>Gets the dimensions of the reference lossless image.</summary>
    private static (int Width, int Height) ReferenceSize
    {
        get
        {
            var file = WebpReferenceFiles.Get(ImageFile);
            return (file.Width, file.Height);
        }
    }

    /// <summary>Rejects forms with an invalid size field.</summary>
    /// <param name="length">The declared form length.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x03U)]
    [Arguments(0x05U)]
    [Arguments(0x7FFFFFF0U)]
    public async Task GetSize_InvalidFormLength_Throws(uint length, CancellationToken cancellationToken)
    {
        var source = Riff(Chunk(Lossless, LosslessPayload()));
        BinaryPrimitives.WriteUInt32LittleEndian(source.AsSpan(sizeof(uint)), length);
        await Assert.That(() => ImageDecoders.GetSize(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects forms whose chunks are missing, truncated or oversized.</summary>
    /// <param name="shape">The kind of malformed form.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(0x02)]
    [Arguments(0x03)]
    [Arguments(0x04)]
    public async Task GetSize_MalformedChunks_Throws(int shape, CancellationToken cancellationToken)
    {
        var source = shape switch
        {
            0 => Riff(Chunk(Exif, [0x01, 0x02])),
            1 => Riff([0x01, 0x02]),
            0x02 => RiffWithOversizedChunk(),
            0x03 => Riff(Chunk(Lossless, [0x2F, 0x00, 0x00])),
            _ => Riff(Chunk(Lossless, [0x00, 0x00, 0x00, 0x00, 0x00, 0x00])),
        };
        await Assert.That(() => ImageDecoders.GetSize(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Skips chunks that are not images before the image.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_UnknownChunkBeforeImage_IsSkipped(CancellationToken cancellationToken)
    {
        var source = Riff(Chunk(Exif, [0x01, 0x02]), Chunk(Lossless, LosslessPayload()));
        var (width, height) = ReferenceSize;
        await Assert.That(ImageDecoders.GetSize(source, cancellationToken)).IsEqualTo(new(width, height));
    }

    /// <summary>Rejects lossless and lossy headers that are invalid.</summary>
    /// <param name="type">The chunk code.</param>
    /// <param name="payloadHex">The payload bytes in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Lossless, "2F00000020")]
    [Arguments(Lossless, "2F00000040")]
    [Arguments(Lossy, "00000000000000000000")]
    [Arguments(Lossy, "019D012A00000000")]
    [Arguments(Lossy, "109D012A00000000FFFF")]
    [Arguments(Lossy, "109D012A0000000000000000")]
    [Arguments(Lossy, "1000009D012A00000100")]
    [Arguments(Lossy, "1000009D012A01000000")]
    public async Task GetSize_InvalidImageHeader_Throws(string type, string payloadHex, CancellationToken cancellationToken)
    {
        var source = Riff(Chunk(type, Convert.FromHexString(payloadHex)));
        await Assert.That(() => ImageDecoders.GetSize(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects extended headers and their images when they are inconsistent.</summary>
    /// <param name="shape">The kind of malformed form.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(0x02)]
    [Arguments(0x03)]
    [Arguments(0x04)]
    [Arguments(0x05)]
    [Arguments(0x06)]
    [Arguments(0x07)]
    [Arguments(0x08)]
    public async Task GetSize_InconsistentExtendedForm_Throws(int shape, CancellationToken cancellationToken)
    {
        var (width, height) = ReferenceSize;
        var header = Chunk(Extended, ExtendedPayload(0, width, height));
        var image = Chunk(Lossless, LosslessPayload());
        var source = shape switch
        {
            0 => Riff(Chunk(Extended, [0x00, 0x00, 0x00])),
            1 => Riff(Chunk(Extended, ExtendedPayload(0, 0x1000000, 0x1000000)), image),
            0x02 => Riff(Chunk(Extended, ExtendedPayload(0, width + 1, height)), image),
            0x03 => Riff(header),
            0x04 => Riff(header, image, image),
            0x05 => Riff(header, image, Chunk(AlphaPlane, [0x00, 0x01, 0x02])),
            0x06 => Riff(header, Chunk(AlphaPlane, [0x00]), image),
            0x07 => Riff(header, header, image),
            _ => Riff(header, Chunk(AlphaPlane, [0x00, 0x01]), Chunk(AlphaPlane, [0x00, 0x01]), Chunk(Lossy, [0x00])),
        };
        await Assert.That(() => ImageDecoders.GetSize(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Reads the size of an extended form that is not animated and has a matching canvas.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_ExtendedStillImage_ReturnsCanvas(CancellationToken cancellationToken)
    {
        var (width, height) = ReferenceSize;
        var source = Riff(Chunk(Extended, ExtendedPayload(0, width, height)), Chunk(Lossless, LosslessPayload()));
        await Assert.That(ImageDecoders.GetSize(source, cancellationToken)).IsEqualTo(new(width, height));
        await Assert.That(ImageFrames.GetCount(source, cancellationToken)).IsEqualTo(1);
    }

    /// <summary>Rejects animations with missing, repeated or truncated controls and frames.</summary>
    /// <param name="shape">The kind of malformed animation.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(0x02)]
    [Arguments(0x03)]
    [Arguments(0x04)]
    [Arguments(0x05)]
    [Arguments(0x06)]
    [Arguments(0x07)]
    [Arguments(0x08)]
    public async Task Decode_MalformedAnimation_Throws(int shape, CancellationToken cancellationToken)
    {
        var (width, height) = ReferenceSize;
        var header = Chunk(Extended, ExtendedPayload(AnimatedFlag, width, height));
        var controls = Chunk(Animation, new byte[6]);
        var source = shape switch
        {
            0 => Riff(header),
            1 => Riff(header, Chunk(Frame, FramePayload(0, 0, width, height, 0))),
            0x02 => Riff(header, Chunk(Animation, [0x00, 0x00])),
            0x03 => Riff(header, controls, Chunk(Frame, FramePayload(0, 0, width, height, 0)), controls),
            0x04 => Riff(header, controls, Chunk(Frame, new byte[0x04])),
            0x05 => Riff(header, controls, Chunk(Frame, FramePayload(0x02, 0, width, height, 0))),
            0x06 => Riff(header, controls, Chunk(Frame, FramePayload(0, 0, width + 1, height, 0))),
            0x07 => Riff(header, controls, Chunk(Frame, [.. FrameHeader(0, 0, width, height), .. Chunk(Exif, [0x01, 0x02])])),
            _ => Riff(header, controls, Chunk(Exif, [0x01, 0x02])),
        };
        await Assert.That(() => ImageFrames.GetCount(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a frame count request for an animation with no frames.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetCount_AnimationWithoutFrames_Throws(CancellationToken cancellationToken)
    {
        var (width, height) = ReferenceSize;
        var source = Riff(Chunk(Extended, ExtendedPayload(AnimatedFlag, width, height)), Chunk(Animation, new byte[6]));
        await Assert.That(() => ImageFrames.GetCount(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Gets the payload of the reference lossless image chunk.</summary>
    /// <returns>The VP8L payload.</returns>
    private static byte[] LosslessPayload()
    {
        var file = WebpReferenceFiles.Get(ImageFile).Bytes;
        var length = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(FormBytes + sizeof(uint)));
        return file.AsSpan(FormBytes + WebpHeaderBytes, length).ToArray();
    }

    /// <summary>Encodes one chunk with its padding byte.</summary>
    /// <param name="type">The four-character code.</param>
    /// <param name="payload">The chunk contents.</param>
    /// <returns>The chunk bytes.</returns>
    private static byte[] Chunk(string type, byte[] payload)
    {
        var chunk = new byte[WebpHeaderBytes + payload.Length + (payload.Length & 1)];
        _ = Encoding.ASCII.GetBytes(type, chunk);
        BinaryPrimitives.WriteInt32LittleEndian(chunk.AsSpan(sizeof(uint)), payload.Length);
        payload.CopyTo(chunk, WebpHeaderBytes);
        return chunk;
    }

    /// <summary>Wraps chunks in a RIFF form.</summary>
    /// <param name="chunks">The encoded chunks.</param>
    /// <returns>The file.</returns>
    private static byte[] Riff(params byte[][] chunks)
    {
        var length = sizeof(uint);
        foreach (var chunk in chunks)
        {
            length += chunk.Length;
        }

        var file = new byte[WebpHeaderBytes + length];
        "RIFF"u8.CopyTo(file);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(sizeof(uint)), length);
        "WEBP"u8.CopyTo(file.AsSpan(WebpHeaderBytes));
        var offset = FormBytes;
        foreach (var chunk in chunks)
        {
            chunk.CopyTo(file, offset);
            offset += chunk.Length;
        }

        return file;
    }

    /// <summary>Builds a form whose only chunk declares more bytes than the form holds.</summary>
    /// <returns>The file.</returns>
    private static byte[] RiffWithOversizedChunk()
    {
        var file = Riff(Chunk(Lossless, [0x2F, 0x00, 0x00, 0x00, 0x00, 0x00]));
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(FormBytes + sizeof(uint)), 0x1000);
        return file;
    }

    /// <summary>Encodes the payload of an extended header.</summary>
    /// <param name="flags">The feature flags.</param>
    /// <param name="width">The canvas width.</param>
    /// <param name="height">The canvas height.</param>
    /// <returns>The ten payload bytes.</returns>
    private static byte[] ExtendedPayload(byte flags, int width, int height)
    {
        var payload = new byte[0x0A];
        payload[0] = flags;
        WriteUInt24(payload.AsSpan(0x04), width - 1);
        WriteUInt24(payload.AsSpan(0x07), height - 1);
        return payload;
    }

    /// <summary>Encodes the fixed part of a frame header.</summary>
    /// <param name="x">The left edge, which must be even.</param>
    /// <param name="y">The top edge, which must be even.</param>
    /// <param name="width">The frame width.</param>
    /// <param name="height">The frame height.</param>
    /// <returns>The sixteen header bytes.</returns>
    private static byte[] FrameHeader(int x, int y, int width, int height)
    {
        var header = new byte[FrameHeaderBytes];
        WriteUInt24(header, x >> 1);
        WriteUInt24(header.AsSpan(0x03), y >> 1);
        WriteUInt24(header.AsSpan(0x06), width - 1);
        WriteUInt24(header.AsSpan(0x09), height - 1);
        return header;
    }

    /// <summary>Encodes a frame that holds the reference lossless image.</summary>
    /// <param name="x">The left edge.</param>
    /// <param name="y">The top edge.</param>
    /// <param name="width">The declared frame width.</param>
    /// <param name="height">The declared frame height.</param>
    /// <param name="flags">The blend and dispose flags.</param>
    /// <returns>The frame payload.</returns>
    private static byte[] FramePayload(int x, int y, int width, int height, byte flags)
    {
        var header = FrameHeader(x, y, width, height);
        header[FrameHeaderBytes - 1] = flags;
        return [.. header, .. Chunk(Lossless, LosslessPayload())];
    }

    /// <summary>Writes a three-byte little-endian field.</summary>
    /// <param name="bytes">Space for the field.</param>
    /// <param name="value">The value.</param>
    private static void WriteUInt24(Span<byte> bytes, int value)
    {
        bytes[0] = (byte)value;
        bytes[1] = (byte)(value >> 0x08);
        bytes[0x02] = (byte)(value >> 0x10);
    }
}
