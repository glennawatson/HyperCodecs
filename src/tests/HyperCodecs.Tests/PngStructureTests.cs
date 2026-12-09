// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Tests;

/// <summary>Checks PNG header, chunk-order and APNG sequencing rules from W3C PNG Second Edition.</summary>
public sealed class PngStructureTests
{
    /// <summary>The IHDR colour type for truecolour.</summary>
    private const byte TrueColour = 2;

    /// <summary>The IHDR colour type for indexed colour.</summary>
    private const byte Indexed = 3;

    /// <summary>The IHDR colour type for truecolour with alpha.</summary>
    private const byte TrueColourAlpha = 6;

    /// <summary>The IHDR colour type for greyscale with alpha.</summary>
    private const byte GreyAlpha = 4;

    /// <summary>The sample depth used by the fixtures.</summary>
    private const byte ByteDepth = 8;

    /// <summary>The length of an IHDR payload.</summary>
    private const int HeaderLength = 13;

    /// <summary>The length of an acTL payload.</summary>
    private const int AnimationControlLength = 8;

    /// <summary>The length of an fcTL payload.</summary>
    private const int FrameControlLength = 26;

    /// <summary>The canvas width of an animation fixture.</summary>
    private const int CanvasWidth = 3;

    /// <summary>The private ancillary chunk type.</summary>
    private const uint Ignored = 0x76704167;

    /// <summary>Gets the PNG signature.</summary>
    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Rejects IHDR chunks with an invalid layout.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="depth">The bit depth.</param>
    /// <param name="color">The colour type.</param>
    /// <param name="methods">The compression, filter and interlace methods in hexadecimal.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(1, 1, ByteDepth, TrueColour, "010000")]
    [Arguments(1, 1, ByteDepth, TrueColour, "000100")]
    [Arguments(1, 1, ByteDepth, TrueColour, "000002")]
    [Arguments(0, 1, ByteDepth, TrueColour, "000000")]
    [Arguments(1, 0, ByteDepth, TrueColour, "000000")]
    [Arguments(1, 1, (byte)3, (byte)0, "000000")]
    [Arguments(1, 1, ByteDepth, (byte)1, "000000")]
    [Arguments(1, 1, (byte)16, Indexed, "000000")]
    [Arguments(1, 1, (byte)4, TrueColour, "000000")]
    public async Task Decode_InvalidHeader_Throws(int width, int height, byte depth, byte color, string methods, CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        writer.Write(Signature);
        PngEncodedChunk.Write(writer, PngChunk.Header, Header(width, height, depth, color, Convert.FromHexString(methods)), token);
        PngEncodedChunk.Write(writer, PngChunk.End, [], token);
        await AssertInvalidAsync(writer.WrittenMemory, token);
    }

    /// <summary>Rejects an IHDR chunk of the wrong length.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_ShortHeader_Throws(CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        writer.Write(Signature);
        PngEncodedChunk.Write(writer, PngChunk.Header, new byte[HeaderLength - 1], token);
        await AssertInvalidAsync(writer.WrittenMemory, token);
    }

    /// <summary>Rejects chunk length fields that are negative or exceed the file.</summary>
    /// <param name="length">The length field.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(0x1000)]
    public async Task Decode_InvalidChunkLength_Throws(int length, CancellationToken token)
    {
        var writer = OpenImage(1, TrueColourAlpha, token);
        Span<byte> framing = stackalloc byte[sizeof(ulong)];
        BinaryPrimitives.WriteInt32BigEndian(framing, length);
        BinaryPrimitives.WriteUInt32BigEndian(framing[sizeof(uint)..], PngChunk.ImageData);
        writer.Write(framing);
        await AssertInvalidAsync(writer.WrittenMemory, token);
    }

    /// <summary>Rejects palette and transparency chunks that violate their ordering and length rules.</summary>
    /// <param name="color">The colour type.</param>
    /// <param name="depth">The bit depth.</param>
    /// <param name="firstType">The first chunk before IDAT, or zero.</param>
    /// <param name="firstLength">The first chunk length.</param>
    /// <param name="secondType">The second chunk before IDAT, or zero.</param>
    /// <param name="secondLength">The second chunk length.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(Indexed, ByteDepth, 0U, 0, 0U, 0)]
    [Arguments(Indexed, ByteDepth, PngChunk.Palette, 0, 0U, 0)]
    [Arguments(Indexed, ByteDepth, PngChunk.Palette, 4, 0U, 0)]
    [Arguments(Indexed, (byte)1, PngChunk.Palette, 9, 0U, 0)]
    [Arguments(Indexed, ByteDepth, PngChunk.Palette, 3, PngChunk.Palette, 3)]
    [Arguments((byte)0, ByteDepth, PngChunk.Palette, 3, 0U, 0)]
    [Arguments(GreyAlpha, ByteDepth, PngChunk.Palette, 3, 0U, 0)]
    [Arguments(TrueColour, ByteDepth, PngChunk.Transparency, 6, PngChunk.Palette, 3)]
    [Arguments((byte)0, ByteDepth, PngChunk.Transparency, 1, 0U, 0)]
    [Arguments(TrueColour, ByteDepth, PngChunk.Transparency, 5, 0U, 0)]
    [Arguments(TrueColour, ByteDepth, PngChunk.Transparency, 6, PngChunk.Transparency, 6)]
    [Arguments(Indexed, ByteDepth, PngChunk.Transparency, 1, 0U, 0)]
    [Arguments(Indexed, ByteDepth, PngChunk.Palette, 3, PngChunk.Transparency, 2)]
    [Arguments(TrueColourAlpha, ByteDepth, PngChunk.Transparency, 2, 0U, 0)]
    [Arguments(GreyAlpha, ByteDepth, PngChunk.Transparency, 2, 0U, 0)]
    [Arguments(TrueColour, ByteDepth, PngChunk.Header, 0, 0U, 0)]
    public async Task Decode_InvalidChunksBeforeImage_Throws(byte color, byte depth, uint firstType, int firstLength, uint secondType, int secondLength, CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        writer.Write(Signature);
        PngEncodedChunk.Write(writer, PngChunk.Header, Header(1, 1, depth, color, new byte[3]), token);
        WriteOptional(writer, firstType, firstLength, token);
        WriteOptional(writer, secondType, secondLength, token);
        PngEncodedChunk.Write(writer, PngChunk.ImageData, Compress(new byte[ImageSize.PixelBytes], token), token);
        PngEncodedChunk.Write(writer, PngChunk.End, [], token);
        await AssertInvalidAsync(writer.WrittenMemory, token);
    }

    /// <summary>Rejects critical chunks, transparency and malformed endings after the image data.</summary>
    /// <param name="type">The chunk after IDAT.</param>
    /// <param name="length">The chunk length.</param>
    /// <param name="trailing">The number of extra bytes after IEND.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(PngChunk.Palette, 3, 0)]
    [Arguments(PngChunk.Transparency, 6, 0)]
    [Arguments(PngChunk.End, 1, 0)]
    [Arguments(PngChunk.End, 0, 0x04)]
    public async Task Decode_InvalidChunksAfterImage_Throws(uint type, int length, int trailing, CancellationToken token)
    {
        var writer = OpenImage(1, TrueColour, token);
        PngEncodedChunk.Write(writer, PngChunk.ImageData, Compress(new byte[ImageSize.PixelBytes], token), token);
        PngEncodedChunk.Write(writer, type, new byte[length], token);
        if (type != PngChunk.End)
        {
            PngEncodedChunk.Write(writer, PngChunk.End, [], token);
        }

        writer.Write(new byte[trailing]);
        await AssertInvalidAsync(writer.WrittenMemory, token);
    }

    /// <summary>Rejects an animation that is not a PNG.</summary>
    /// <param name="token">Cancels the check.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task GetFrameCount_NotPng_Throws(CancellationToken token) =>
        await Assert.That(() => PngAnimation.GetFrameCount(new byte[0x20], token)).Throws<InvalidDataException>();

    /// <summary>Rejects a PNG whose IDAT carries no data.</summary>
    /// <param name="token">Cancels the check.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task GetFrameCount_EmptyImageData_Throws(CancellationToken token)
    {
        var image = BuildAnimation("i0", token);
        await Assert.That(() => PngAnimation.GetFrameCount(image, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects animation chunks that are misplaced, repeated or sequenced incorrectly.</summary>
    /// <param name="script">The chunk script: a1 acTL, as short acTL, a0 empty acTL, i IDAT, f fcTL, n narrow fcTL, d fdAT, s short fdAT, q bad sequence.</param>
    /// <param name="token">Cancels the check.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments("as")]
    [Arguments("a1 a1")]
    [Arguments("a1 i a1")]
    [Arguments("a0")]
    [Arguments("a1 n i")]
    [Arguments("a1 i f")]
    [Arguments("a1 i f d f d")]
    [Arguments("a1 i f i")]
    [Arguments("a1 i f a1")]
    [Arguments("a1 f d")]
    [Arguments("a1 i f s")]
    [Arguments("a1 i d")]
    [Arguments("a2 i f d")]
    [Arguments("a1 i q f d")]
    public async Task GetFrameCount_InvalidAnimation_Throws(string script, CancellationToken token)
    {
        var image = BuildAnimation(script, token);
        await Assert.That(() => PngAnimation.GetFrameCount(image, token)).Throws<InvalidDataException>();
    }

    /// <summary>Accepts the acTL chunk after the default image's fcTL, as section 5.6 allows.</summary>
    /// <param name="token">Cancels the check.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task GetFrameCount_AnimationControlAfterFrameControl_IsAccepted(CancellationToken token)
    {
        var image = BuildAnimation("f a1 i", token);
        await Assert.That(PngAnimation.GetFrameCount(image, token)).IsEqualTo(1);
    }

    /// <summary>Rejects chunks in the wrong frame when the frame reader is used directly.</summary>
    /// <param name="script">The chunk script.</param>
    /// <param name="token">Cancels the check.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments("a1 i f i")]
    [Arguments("a1 f d")]
    [Arguments("a1 f a1")]
    public async Task Reader_ChunkInTheWrongFrame_Throws(string script, CancellationToken token)
    {
        var image = BuildAnimation(script, token);
        await Assert.That(() => ReadFrames(image, token)).Throws<InvalidDataException>();
    }

    /// <summary>Reads frames until the reader reports the end.</summary>
    /// <param name="image">The animated PNG.</param>
    /// <param name="token">Cancels reading.</param>
    private static void ReadFrames(byte[] image, CancellationToken token)
    {
        const int FirstChunk = 33;
        var reader = new PngAnimationReader(image, FirstChunk, new(CanvasWidth, 1));
        var more = true;
        while (more)
        {
            more = reader.TryRead(out _, token);
        }
    }

    /// <summary>Builds an APNG on a three-pixel canvas from a space-separated chunk script.</summary>
    /// <param name="script">The chunk script.</param>
    /// <param name="token">Cancels chunk writes.</param>
    /// <returns>The encoded file.</returns>
    private static byte[] BuildAnimation(string script, CancellationToken token)
    {
        var writer = OpenImage(CanvasWidth, TrueColourAlpha, token);
        var row = Compress(new byte[CanvasWidth * ImageSize.PixelBytes], token);
        var sequence = 0U;
        foreach (var step in script.Split(' '))
        {
            WriteStep(writer, step, row, ref sequence, token);
        }

        PngEncodedChunk.Write(writer, PngChunk.End, [], token);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Writes one script step as a chunk.</summary>
    /// <param name="writer">The PNG writer.</param>
    /// <param name="step">The script step.</param>
    /// <param name="row">The compressed row.</param>
    /// <param name="sequence">The next sequence number.</param>
    /// <param name="token">Cancels the write.</param>
    private static void WriteStep(ArrayBufferWriter<byte> writer, string step, byte[] row, ref uint sequence, CancellationToken token)
    {
        if (step == "q")
        {
            sequence = 0x05;
            return;
        }

        var (type, payload) = StepChunk(step, row, sequence);
        PngEncodedChunk.Write(writer, type, payload, token);
        if (type is PngAnimationReader.FrameControl || (type is PngAnimationReader.FrameData && step == "d"))
        {
            sequence++;
        }
    }

    /// <summary>Maps a script step to a chunk type and payload.</summary>
    /// <param name="step">The script step.</param>
    /// <param name="row">The compressed row.</param>
    /// <param name="sequence">The sequence number for fcTL and fdAT.</param>
    /// <returns>The chunk type and payload.</returns>
    private static (uint Type, byte[] Payload) StepChunk(string step, byte[] row, uint sequence) => step switch
    {
        "as" => (PngAnimationReader.AnimationControl, new byte[AnimationControlLength / 0x02]),
        "a0" => (PngAnimationReader.AnimationControl, AnimationControl(0)),
        "a1" => (PngAnimationReader.AnimationControl, AnimationControl(1)),
        "a2" => (PngAnimationReader.AnimationControl, AnimationControl(0x02)),
        "f" => (PngAnimationReader.FrameControl, FrameControl(CanvasWidth, sequence)),
        "n" => (PngAnimationReader.FrameControl, FrameControl(1, sequence)),
        "i" => (PngChunk.ImageData, row),
        "i0" => (PngChunk.ImageData, []),
        "d" => (PngAnimationReader.FrameData, FrameData(row, sequence)),
        "s" => (PngAnimationReader.FrameData, new byte[0x02]),
        _ => (Ignored, []),
    };

    /// <summary>Builds an acTL payload.</summary>
    /// <param name="count">The declared frame count.</param>
    /// <returns>The payload.</returns>
    private static byte[] AnimationControl(int count)
    {
        var control = new byte[AnimationControlLength];
        BinaryPrimitives.WriteInt32BigEndian(control, count);
        return control;
    }

    /// <summary>Builds an fcTL payload for a one-row rectangle at the origin.</summary>
    /// <param name="width">The rectangle width.</param>
    /// <param name="sequence">The sequence number.</param>
    /// <returns>The payload.</returns>
    private static byte[] FrameControl(int width, uint sequence)
    {
        var data = new byte[FrameControlLength];
        BinaryPrimitives.WriteUInt32BigEndian(data, sequence);
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(sizeof(uint)), width);
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(ByteDepth), 1);
        return data;
    }

    /// <summary>Builds an fdAT payload.</summary>
    /// <param name="payload">The compressed data.</param>
    /// <param name="sequence">The sequence number.</param>
    /// <returns>The payload.</returns>
    private static byte[] FrameData(byte[] payload, uint sequence)
    {
        var data = new byte[sizeof(uint) + payload.Length];
        BinaryPrimitives.WriteUInt32BigEndian(data, sequence);
        payload.CopyTo(data.AsSpan(sizeof(uint)));
        return data;
    }

    /// <summary>Builds an IHDR payload.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="depth">The bit depth.</param>
    /// <param name="color">The colour type.</param>
    /// <param name="methods">The compression, filter and interlace bytes.</param>
    /// <returns>The 13 header bytes.</returns>
    private static byte[] Header(int width, int height, byte depth, byte color, ReadOnlySpan<byte> methods)
    {
        var header = new byte[HeaderLength];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(sizeof(int)), height);
        header[ByteDepth] = depth;
        header[ByteDepth + 1] = color;
        methods.CopyTo(header.AsSpan(ByteDepth + 0x02));
        return header;
    }

    /// <summary>Writes the signature and a valid header of the given width.</summary>
    /// <param name="width">The width.</param>
    /// <param name="color">The colour type.</param>
    /// <param name="token">Cancels the chunk write.</param>
    /// <returns>A writer positioned after IHDR.</returns>
    private static ArrayBufferWriter<byte> OpenImage(int width, byte color, CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        writer.Write(Signature);
        PngEncodedChunk.Write(writer, PngChunk.Header, Header(width, 1, ByteDepth, color, new byte[3]), token);
        return writer;
    }

    /// <summary>Writes a chunk when its type is not zero.</summary>
    /// <param name="writer">The PNG writer.</param>
    /// <param name="type">The chunk type, or zero.</param>
    /// <param name="length">The payload length.</param>
    /// <param name="token">Cancels the write.</param>
    private static void WriteOptional(ArrayBufferWriter<byte> writer, uint type, int length, CancellationToken token)
    {
        if (type != 0)
        {
            PngEncodedChunk.Write(writer, type, new byte[length], token);
        }
    }

    /// <summary>Compresses one unfiltered row.</summary>
    /// <param name="pixels">The raw sample bytes.</param>
    /// <param name="token">Cancels the work.</param>
    /// <returns>The zlib stream.</returns>
    private static byte[] Compress(ReadOnlySpan<byte> pixels, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var payload = new MemoryStream();
        using (var zlib = new ZLibStream(payload, CompressionLevel.NoCompression, leaveOpen: true))
        {
            zlib.WriteByte(0);
            zlib.Write(pixels);
        }

        return payload.ToArray();
    }

    /// <summary>Verifies that the public decoder reports invalid data.</summary>
    /// <param name="image">The encoded file.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    private static async Task AssertInvalidAsync(ReadOnlyMemory<byte> image, CancellationToken token)
    {
        var pixels = new byte[CanvasWidth * ImageSize.PixelBytes];
        await Assert.That(() => ImageDecoders.Decode(image, pixels, token)).Throws<InvalidDataException>();
    }
}
