// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Text;
using HyperCodecs.Images;
using HyperCodecs.Images.Webp;

namespace HyperCodecs.Tests;

/// <summary>Checks WebP RIFF framing, chunk padding and lossy animation blending from RFC 9649.</summary>
public sealed class WebpStructureTests
{
    /// <summary>The length of a RIFF chunk header.</summary>
    private const int HeaderBytes = 8;

    /// <summary>The length of the form type and size prefix.</summary>
    private const int FormBytes = 12;

    /// <summary>The offset of the flags byte in an ANMF payload.</summary>
    private const int FrameFlags = 15;

    /// <summary>The bit that disables alpha blending in the ANMF flags.</summary>
    private const byte NoBlend = 0x02;

    /// <summary>The bytes of the width and height fields.</summary>
    private const int CanvasFields = 6;

    /// <summary>The offset of the width field in an ANMF payload.</summary>
    private const int FrameWidthField = 6;

    /// <summary>The length of an ANMF header.</summary>
    private const int FrameHeaderBytes = 16;

    /// <summary>The flag that marks an animation in VP8X.</summary>
    private const byte AnimatedFlag = 0x02;

    /// <summary>The length of a VP8X payload.</summary>
    private const int ExtendedBytes = 10;

    /// <summary>The length of an ANIM payload.</summary>
    private const int ControlBytes = 6;

    /// <summary>The reference file that has a lossy animation with alpha.</summary>
    private const string LossyAlpha = "an-alpha-lossy";

    /// <summary>Decodes lossy alpha frames with blending on, which clears hidden colour.</summary>
    /// <param name="blend">Whether to blend rather than replace.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Decode_LossyAlphaAnimation_HonoursTheBlendFlag(bool blend, CancellationToken token)
    {
        var file = WebpReferenceFiles.Get(LossyAlpha);
        var bytes = file.Bytes;
        var position = 0;
        while (true)
        {
            var found = bytes.AsSpan(position).IndexOf("ANMF"u8);
            if (found < 0)
            {
                break;
            }

            position += found;
            bytes[position + HeaderBytes + FrameFlags] = blend ? (byte)(bytes[position + HeaderBytes + FrameFlags] & ~NoBlend) : (byte)(bytes[position + HeaderBytes + FrameFlags] | NoBlend);
            position += sizeof(uint);
        }

        var output = new byte[file.Width * file.Height * ImageSize.PixelBytes];
        await Assert.That(ImageFrames.Decode(bytes, 0, output, token)).IsEqualTo(new(file.Width, file.Height));
        await Assert.That(ImageFrames.Decode(bytes, 1, output, token)).IsEqualTo(new(file.Width, file.Height));
    }

    /// <summary>Blends a lossy alpha frame that fills the whole canvas.</summary>
    /// <param name="blend">Whether to blend rather than replace.</param>
    /// <param name="name">The reference file.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(true, LossyAlpha)]
    [Arguments(false, LossyAlpha)]
    [Arguments(true, "an-lossy")]
    [Arguments(false, "an-lossy")]
    public async Task Decode_FullCanvasLossyFrame_HonoursTheBlendFlag(bool blend, string name, CancellationToken token)
    {
        const int CanvasOffset = FormBytes + HeaderBytes + 4;
        var bytes = WebpReferenceFiles.Get(name).Bytes;
        var first = bytes.AsSpan().IndexOf("ANMF"u8);
        var second = bytes.AsSpan(first + 1).IndexOf("ANMF"u8) + first + 1;
        var truncated = bytes[..second];
        BinaryPrimitives.WriteInt32LittleEndian(truncated.AsSpan(sizeof(uint)), truncated.Length - HeaderBytes);
        var frame = truncated.AsSpan(first + HeaderBytes);
        frame[..FrameWidthField].Clear();
        frame.Slice(FrameWidthField, CanvasFields).CopyTo(truncated.AsSpan(CanvasOffset));
        truncated[first + HeaderBytes + FrameFlags] = blend ? (byte)0 : NoBlend;
        var width = (frame[6] | (frame[7] << 8)) + 1;
        var height = (frame[9] | (frame[10] << 8)) + 1;
        var output = new byte[width * height * ImageSize.PixelBytes];
        await Assert.That(ImageDecoders.Decode(truncated, output, token)).IsEqualTo(new(width, height));
        await Assert.That(ImageFrames.Decode(truncated, 0, output, token)).IsEqualTo(new(width, height));
        await Assert.That(ImageDecoders.GetSize(truncated, token)).IsEqualTo(new(width, height));
    }

    /// <summary>Rejects a lossy frame whose rectangle is narrower than its image.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task GetCount_LossyFrameRectangleMismatch_Throws(CancellationToken token)
    {
        var bytes = WebpReferenceFiles.Get(LossyAlpha).Bytes;
        var position = bytes.AsSpan().IndexOf("ANMF"u8) + HeaderBytes + FrameWidthField;
        bytes[position]--;
        await Assert.That(() => ImageFrames.GetCount(bytes, token)).Throws<InvalidDataException>();
    }

    /// <summary>Counts one frame in a still image.</summary>
    /// <param name="token">Cancels the work.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task GetCount_StillImage_IsOne(CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        ImageEncoders.Encode("webp", new byte[ImageSize.PixelBytes], new(1, 1), writer, token);
        await Assert.That(ImageFrames.GetCount(writer.WrittenSpan, token)).IsEqualTo(1);
    }

    /// <summary>Rejects forms that hold no image.</summary>
    /// <param name="withMetadata">Whether the form holds a metadata chunk.</param>
    /// <param name="token">Cancels the work.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task GetCount_FormWithoutImage_Throws(bool withMetadata, CancellationToken token)
    {
        var source = withMetadata ? Riff(Chunk("EXIF", [1, 0x02])) : Riff();
        await Assert.That(() => ImageFrames.GetCount(source, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects data that does not start with a RIFF WebP form.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task DeclaredForm_NotRiff_Throws() =>
        await Assert.That(static () => WebpContainer.DeclaredForm(new byte[FormBytes])).Throws<InvalidDataException>();

    /// <summary>Rejects an odd-sized chunk whose padding byte is not zero.</summary>
    /// <param name="token">Cancels the work.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task GetCount_NonZeroPadding_Throws(CancellationToken token)
    {
        var source = Riff(Chunk("EXIF", [1, 0x02, 0x03]), Chunk("EXIF", [1, 0x02]));
        source[FormBytes + HeaderBytes + 0x03] = 1;
        await Assert.That(() => ImageFrames.GetCount(source, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an odd-sized chunk at the end of a frame that has no padding byte.</summary>
    /// <param name="token">Cancels the work.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task GetCount_FrameEndingInUnpaddedChunk_Throws(CancellationToken token)
    {
        var tail = new byte[HeaderBytes + 1];
        "EXIF"u8.CopyTo(tail);
        tail[sizeof(uint)] = 1;
        var source = Riff(Extended(AnimatedFlag), Chunk("ANIM", new byte[ControlBytes]), Chunk("ANMF", [.. new byte[FrameHeaderBytes], .. tail]));
        await Assert.That(() => ImageFrames.GetCount(source, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an animated form that has no frames when decoding as a still.</summary>
    /// <param name="token">Cancels the work.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_AnimationWithoutFrames_Throws(CancellationToken token)
    {
        var source = Riff(Extended(AnimatedFlag), Chunk("ANIM", new byte[ControlBytes]));
        var output = new byte[ImageSize.PixelBytes];
        await Assert.That(() => ImageDecoders.Decode(source, output, token)).Throws<InvalidDataException>();
    }

    /// <summary>Skips unknown chunks between the extended header and the animation controls.</summary>
    /// <param name="token">Cancels the work.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task GetCount_UnknownChunkBeforeControls_IsSkipped(CancellationToken token)
    {
        var encoded = new MemoryStream();
        var size = new ImageSize(1, 1);
        WebpAnimationEncoder.Encode([new(new byte[ImageSize.PixelBytes], size, TimeSpan.Zero)], size, 0, 0, encoded, token);
        var bytes = encoded.ToArray();
        var control = bytes.AsSpan().IndexOf("ANIM"u8);
        var inserted = Chunk("EXIF", [1, 0x02]);
        byte[] widened = [.. bytes[..control], .. inserted, .. bytes[control..]];
        BinaryPrimitives.WriteInt32LittleEndian(widened.AsSpan(sizeof(uint)), widened.Length - HeaderBytes);
        await Assert.That(ImageFrames.GetCount(widened, token)).IsEqualTo(1);
    }

    /// <summary>Requires a seekable destination for an animation.</summary>
    /// <param name="token">Cancels the work.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Encode_ForwardOnlyStream_Throws(CancellationToken token)
    {
        await using var stream = new ForwardOnlyStream();
        var size = new ImageSize(1, 1);
        await Assert.That(() => WebpAnimationEncoder.Encode([new(new byte[ImageSize.PixelBytes], size, TimeSpan.Zero)], size, 0, 0, stream, token))
            .Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Builds a VP8X chunk.</summary>
    /// <param name="flags">The feature flags.</param>
    /// <returns>The encoded chunk.</returns>
    private static byte[] Extended(byte flags)
    {
        var payload = new byte[ExtendedBytes];
        payload[0] = flags;
        return Chunk("VP8X", payload);
    }

    /// <summary>Encodes one chunk with its padding byte.</summary>
    /// <param name="type">The four-character code.</param>
    /// <param name="payload">The chunk contents.</param>
    /// <returns>The chunk bytes.</returns>
    private static byte[] Chunk(string type, byte[] payload)
    {
        var chunk = new byte[HeaderBytes + payload.Length + (payload.Length & 1)];
        _ = Encoding.ASCII.GetBytes(type, chunk);
        BinaryPrimitives.WriteInt32LittleEndian(chunk.AsSpan(sizeof(uint)), payload.Length);
        payload.CopyTo(chunk, HeaderBytes);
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

        var file = new byte[HeaderBytes + length];
        "RIFF"u8.CopyTo(file);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(sizeof(uint)), length);
        "WEBP"u8.CopyTo(file.AsSpan(HeaderBytes));
        var offset = FormBytes;
        foreach (var chunk in chunks)
        {
            chunk.CopyTo(file, offset);
            offset += chunk.Length;
        }

        return file;
    }

    /// <summary>A writable stream that cannot seek.</summary>
    private sealed class ForwardOnlyStream : MemoryStream
    {
        /// <summary>Gets a value indicating whether the stream can seek, which it cannot.</summary>
        public override bool CanSeek => false;
    }
}
