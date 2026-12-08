// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Webp;

/// <summary>Reads the RIFF layout of WebP still images and animations.</summary>
internal static class WebpContainer
{
    /// <summary>The number of bytes in an extended dimension field.</summary>
    internal const int DimensionBytes = 3;

    /// <summary>The size of the enclosing RIFF header and form type.</summary>
    private const int FormBytes = WebpChunk.HeaderBytes + sizeof(uint);

    /// <summary>The first byte for the canvas width in an extended header.</summary>
    private const int CanvasWidthOffset = 4;

    /// <summary>The required fields in the extended header.</summary>
    private const int ExtendedBytes = CanvasWidthOffset + (DimensionBytes * 2);

    /// <summary>The VP8X feature bit announcing animation.</summary>
    private const int AnimatedFlag = 0x02;

    /// <summary>The bit shift of the highest byte in a 24-bit dimension.</summary>
    private const int HighDimensionByte = 16;

    /// <summary>Identifies the RIFF and WEBP form identifiers.</summary>
    /// <param name="source">The file to check.</param>
    /// <returns>Whether a whole WebP form header is present.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Matches(ReadOnlySpan<byte> source) =>
        source.Length >= FormBytes && source[..sizeof(uint)].SequenceEqual("RIFF"u8)
        && source[WebpChunk.HeaderBytes..FormBytes].SequenceEqual("WEBP"u8);

    /// <summary>Reads and validates the WebP layout without decoding the pixels.</summary>
    /// <param name="source">The entire file.</param>
    /// <param name="cancellationToken">Cancels layout discovery.</param>
    /// <returns>The layout for the first displayed frame.</returns>
    /// <exception cref="InvalidDataException">The form contains no valid image chunk.</exception>
    internal static WebpFrameLayout Read(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var data = DeclaredForm(source);
        var position = FormBytes;
        while (position < data.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var chunk = WebpChunk.Read(data, ref position);
            if (chunk.Type == WebpChunk.Extended)
            {
                return ReadExtended(data, position, chunk, cancellationToken);
            }

            if (!IsImage(chunk.Type))
            {
                continue;
            }

            var image = ReadImage(data, position, chunk, out var alpha, cancellationToken);
            var size = WebpFrameHeader.Read(image, data);
            return new(size, size, image, 0, 0, Blend: false, alpha);
        }

        throw new InvalidDataException("WebP image chunk is missing.");
    }

    /// <summary>Reads just enough of the bounded form to open an animation.</summary>
    /// <param name="data">The declared form.</param>
    /// <param name="token">Cancels scanning.</param>
    /// <param name="animation">The animation controls when present.</param>
    /// <returns>Whether the file declares animation.</returns>
    internal static bool TryOpenAnimation(ReadOnlySpan<byte> data, CancellationToken token, out WebpAnimationInformation animation)
    {
        animation = default;
        var position = FormBytes;
        while (position < data.Length)
        {
            token.ThrowIfCancellationRequested();
            var chunk = WebpChunk.Read(data, ref position);
            if (chunk.Type == WebpChunk.Extended)
            {
                var header = chunk.Payload(data);
                var canvas = ReadCanvas(header);
                if ((header[0] & AnimatedFlag) == 0)
                {
                    return false;
                }

                animation = WebpAnimation.ReadInformation(data, position, canvas, token);
                return true;
            }

            if (IsImage(chunk.Type))
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>Searches a still or nested frame for its single image chunk.</summary>
    /// <param name="data">The input up to the end of the containing chunk.</param>
    /// <param name="position">The starting offset.</param>
    /// <param name="image">A parsed image chunk if one is already known.</param>
    /// <param name="alpha">The separate alpha chunk if present.</param>
    /// <param name="cancellationToken">Cancels chunk traversal.</param>
    /// <returns>The coded frame chunk.</returns>
    /// <exception cref="InvalidDataException">The frame has an invalid sequence of image chunks.</exception>
    internal static WebpChunk ReadImage(ReadOnlySpan<byte> data, int position, WebpChunk image, out WebpChunk alpha, CancellationToken cancellationToken)
    {
        alpha = default;
        while (position < data.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var chunk = WebpChunk.Read(data, ref position);
            if (chunk.Type == WebpChunk.Alpha)
            {
                ValidateAlpha(chunk, image, alpha.Type != 0);
                alpha = chunk;
            }
            else if (IsImage(chunk.Type))
            {
                image = image.Type == 0 ? chunk : throw new InvalidDataException("Multiple WebP image chunks in one frame.");
            }
            else if (chunk.Type == WebpChunk.Extended)
            {
                throw new InvalidDataException("Unexpected WebP extended header.");
            }
        }

        return image.Type != 0 ? image : throw new InvalidDataException("WebP frame has no compressed image.");
    }

    /// <summary>Reads a three-byte little-endian WebP field.</summary>
    /// <param name="bytes">At least three bytes.</param>
    /// <returns>The unsigned field value.</returns>
    internal static int ReadUInt24(ReadOnlySpan<byte> bytes) =>
        BinaryPrimitives.ReadUInt16LittleEndian(bytes) | (bytes[sizeof(ushort)] << HighDimensionByte);

    /// <summary>Writes an already bounded three-byte little-endian WebP field.</summary>
    /// <param name="bytes">Space for the field.</param>
    /// <param name="value">The unsigned field value.</param>
    internal static void WriteUInt24(Span<byte> bytes, int value)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)value);
        bytes[sizeof(ushort)] = (byte)(value >> HighDimensionByte);
    }

    /// <summary>Limits input to the RIFF size declared by the file.</summary>
    /// <param name="source">The file bytes.</param>
    /// <returns>The declared form.</returns>
    /// <exception cref="InvalidDataException">The form signature or length is invalid.</exception>
    internal static ReadOnlySpan<byte> DeclaredForm(ReadOnlySpan<byte> source)
    {
        if (!Matches(source))
        {
            throw new InvalidDataException("Invalid WebP RIFF form.");
        }

        var length = BinaryPrimitives.ReadUInt32LittleEndian(source[sizeof(uint)..]);
        if (length < sizeof(uint) || (length & 1) != 0 || length > (uint)(source.Length - WebpChunk.HeaderBytes))
        {
            throw new InvalidDataException("Invalid WebP RIFF size.");
        }

        return source[..((int)length + WebpChunk.HeaderBytes)];
    }

    /// <summary>Reads extended canvas dimensions and selects the appropriate frame layout.</summary>
    /// <param name="data">The bounded RIFF form.</param>
    /// <param name="position">The offset after the extended header.</param>
    /// <param name="chunk">The extended header chunk.</param>
    /// <param name="cancellationToken">Cancels traversal.</param>
    /// <returns>The first displayed frame.</returns>
    /// <exception cref="InvalidDataException">The extended dimensions are invalid or inconsistent with the frame.</exception>
    private static WebpFrameLayout ReadExtended(ReadOnlySpan<byte> data, int position, WebpChunk chunk, CancellationToken cancellationToken)
    {
        var header = chunk.Payload(data);
        var canvas = ReadCanvas(header);
        if ((header[0] & AnimatedFlag) != 0)
        {
            return WebpAnimation.Read(data, position, canvas, cancellationToken);
        }

        var image = ReadImage(data, position, default, out var alpha, cancellationToken);
        var size = WebpFrameHeader.Read(image, data);
        return size == canvas
            ? new(canvas, size, image, 0, 0, Blend: false, alpha)
            : throw new InvalidDataException("WebP frame and canvas dimensions differ.");
    }

    /// <summary>Reads and bounds the logical screen dimensions in VP8X.</summary>
    /// <param name="header">The extended header payload.</param>
    /// <returns>The canvas dimensions.</returns>
    /// <exception cref="InvalidDataException">The extended header is short or the dimensions are invalid.</exception>
    private static ImageSize ReadCanvas(ReadOnlySpan<byte> header)
    {
        if (header.Length < ExtendedBytes)
        {
            throw new InvalidDataException("Truncated WebP extended header.");
        }

        var width = ReadUInt24(header[CanvasWidthOffset..]) + 1;
        var height = ReadUInt24(header[(CanvasWidthOffset + DimensionBytes)..]) + 1;
        if ((long)width * height > uint.MaxValue)
        {
            throw new InvalidDataException("Invalid WebP canvas area.");
        }

        return new(width, height);
    }

    /// <summary>Determines whether a four-character code is a compressed image.</summary>
    /// <param name="type">The four-character code.</param>
    /// <returns>Whether the chunk carries VP8 or VP8L data.</returns>
    private static bool IsImage(uint type) => type is WebpChunk.Lossless or WebpChunk.Lossy;

    /// <summary>Checks placement and the minimum length of a separate alpha chunk.</summary>
    /// <param name="chunk">The alpha chunk.</param>
    /// <param name="image">The image chunk, if it was already read.</param>
    /// <param name="alreadySeen">Whether a previous alpha chunk was read.</param>
    /// <exception cref="InvalidDataException">The alpha chunk has invalid length or placement.</exception>
    private static void ValidateAlpha(WebpChunk chunk, WebpChunk image, bool alreadySeen)
    {
        if (alreadySeen || image.Type != 0 || chunk.Length <= 1)
        {
            throw new InvalidDataException("Invalid WebP alpha chunk placement or length.");
        }
    }
}
