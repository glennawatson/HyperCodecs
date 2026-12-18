// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Webp;

/// <summary>Writes the WebP animation RIFF headers in RFC 9649 §§2.3 and 2.7.1.1.</summary>
internal static class WebpAnimationEncoding
{
    /// <summary>The ANMF chunk header and the sixteen bytes describing a frame rectangle.</summary>
    internal const int FramePrefix = WebpChunk.HeaderBytes + FrameFields;

    /// <summary>The maximum value of a 24-bit dimension or delay field.</summary>
    internal const int MaximumUInt24 = 0xFF_FFFF;

    /// <summary>The maximum RIFF size field when the whole file is at most 4 GiB minus two.</summary>
    internal const uint MaximumRiffSize = uint.MaxValue - WebpChunk.HeaderBytes - 1;

    /// <summary>The bytes occupied by the RIFF, VP8X and ANIM headers.</summary>
    internal const int HeaderBytes = FormSize + WebpChunk.HeaderBytes + ExtendedFields + WebpChunk.HeaderBytes + AnimationFields;

    /// <summary>The RIFF header through the WebP form identifier.</summary>
    private const int FormSize = WebpChunk.HeaderBytes + sizeof(uint);

    /// <summary>The VP8X payload size.</summary>
    private const int ExtendedFields = 10;

    /// <summary>The ANIM payload size.</summary>
    private const int AnimationFields = sizeof(uint) + sizeof(ushort);

    /// <summary>The ANMF fixed payload size, before nested chunks.</summary>
    private const int FrameFields = 16;

    /// <summary>The animation bit in VP8X.</summary>
    private const byte Animated = 0x02;

    /// <summary>The alpha channel bit in VP8X.</summary>
    private const byte Alpha = 0x10;

    /// <summary>The offset of the canvas width in the extended chunk.</summary>
    private const int CanvasWidth = sizeof(uint);

    /// <summary>The offset of the canvas height in the extended chunk.</summary>
    private const int CanvasHeight = CanvasWidth + WebpContainer.DimensionBytes;

    /// <summary>The offset of the frame width in ANMF.</summary>
    private const int FrameWidth = 6;

    /// <summary>The offset of the frame height in ANMF.</summary>
    private const int FrameHeight = 9;

    /// <summary>The offset of the duration in ANMF.</summary>
    private const int FrameDelay = 12;

    /// <summary>Writes the RIFF form, canvas and global animation controls.</summary>
    /// <param name="bytes">The output header.</param>
    /// <param name="size">The canvas dimensions.</param>
    /// <param name="riffSize">The RIFF size, excluding its identifier and length field.</param>
    /// <param name="alpha">Whether any frame uses alpha.</param>
    /// <param name="loops">The loop count, with zero for infinite playback.</param>
    /// <param name="background">The 0xAARRGGBB background used at playback.</param>
    internal static void WriteHeader(Span<byte> bytes, ImageSize size, uint riffSize, bool alpha, ushort loops, uint background)
    {
        "RIFF"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes[sizeof(uint)..], riffSize);
        "WEBPVP8X"u8.CopyTo(bytes[WebpChunk.HeaderBytes..]);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes[(FormSize + sizeof(uint))..], ExtendedFields);
        var extended = bytes[(FormSize + WebpChunk.HeaderBytes)..];
        BinaryPrimitives.WriteUInt32LittleEndian(extended, Animated | (alpha ? Alpha : 0U));
        WebpContainer.WriteUInt24(extended[CanvasWidth..], size.Width - 1);
        WebpContainer.WriteUInt24(extended[CanvasHeight..], size.Height - 1);
        var animation = extended[ExtendedFields..];
        "ANIM"u8.CopyTo(animation);
        BinaryPrimitives.WriteUInt32LittleEndian(animation[sizeof(uint)..], AnimationFields);
        BinaryPrimitives.WriteUInt32LittleEndian(animation[WebpChunk.HeaderBytes..], background);
        BinaryPrimitives.WriteUInt16LittleEndian(animation[(WebpChunk.HeaderBytes + sizeof(uint))..], loops);
    }

    /// <summary>Writes ANMF before its nested VP8L chunk.</summary>
    /// <param name="bytes">The output window.</param>
    /// <param name="size">The frame dimensions.</param>
    /// <param name="output">The frame offset, flags and delay.</param>
    /// <param name="payload">The VP8L length before RIFF padding.</param>
    internal static void WriteFrameHeader(Span<byte> bytes, ImageSize size, WebpImageOutput output, uint payload)
    {
        "ANMF"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes[sizeof(uint)..], FrameFields + WebpChunk.HeaderBytes + payload + (payload & 1));
        var frame = bytes[WebpChunk.HeaderBytes..];
        WebpContainer.WriteUInt24(frame, output.X);
        WebpContainer.WriteUInt24(frame[WebpContainer.DimensionBytes..], output.Y);
        WebpContainer.WriteUInt24(frame[FrameWidth..], size.Width - 1);
        WebpContainer.WriteUInt24(frame[FrameHeight..], size.Height - 1);
        WebpContainer.WriteUInt24(frame[FrameDelay..], output.Milliseconds);
        frame[FrameFields - 1] = output.Flags;
    }
}
