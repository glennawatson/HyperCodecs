// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Qoi;

/// <summary>Decodes a Quite OK Image into caller-owned RGBA storage.</summary>
internal static class QoiImage
{
    /// <summary>The offset of the big-endian image width.</summary>
    internal const int WidthOffset = sizeof(uint);

    /// <summary>The offset of the big-endian image height.</summary>
    internal const int HeightOffset = WidthOffset + sizeof(uint);

    /// <summary>The offset of the channel count.</summary>
    internal const int ChannelsOffset = HeightOffset + sizeof(uint);

    /// <summary>The offset of the colour space byte.</summary>
    internal const int ColorSpaceOffset = ChannelsOffset + 1;

    /// <summary>The complete header length.</summary>
    internal const int HeaderLength = ColorSpaceOffset + 1;

    /// <summary>The RGB channel count and length of a literal RGB payload.</summary>
    internal const int RedGreenBlueLength = 3;

    /// <summary>The number of previous pixel slots.</summary>
    internal const int IndexLength = 64;

    /// <summary>The lower six bits of a short-tag chunk.</summary>
    internal const byte ShortPayload = IndexLength - 1;

    /// <summary>The leading byte of a literal RGB chunk.</summary>
    internal const byte RedGreenBlueTag = 0xFE;

    /// <summary>The leading byte of a literal RGBA chunk.</summary>
    internal const byte RedGreenBlueAlphaTag = 0xFF;

    /// <summary>The first short tag for a small RGB difference.</summary>
    internal const byte DifferenceStart = 0x40;

    /// <summary>The first short tag for a green-based RGB difference.</summary>
    internal const byte LumaStart = 0x80;

    /// <summary>The first short tag for a repeated pixel.</summary>
    internal const byte RunStart = 0xC0;

    /// <summary>Gets the image signature.</summary>
    internal static ReadOnlySpan<byte> Signature => "qoif"u8;

    /// <summary>Gets the fixed byte sequence at the end of the image.</summary>
    internal static ReadOnlySpan<byte> EndMarker => [0, 0, 0, 0, 0, 0, 0, 1];

    /// <summary>Checks for the four-byte QOI signature.</summary>
    /// <param name="source">The encoded image.</param>
    /// <returns>Whether the signature matches.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Matches(ReadOnlySpan<byte> source) => source.StartsWith(Signature);

    /// <summary>Reads dimensions from a complete QOI header without reading any pixel chunks.</summary>
    /// <param name="source">The encoded image with a QOI signature.</param>
    /// <returns>The dimensions of the image.</returns>
    /// <exception cref="InvalidDataException">The header is invalid or its dimensions exceed the output span limit.</exception>
    internal static ImageSize GetSize(ReadOnlySpan<byte> source)
    {
        if (source.Length < HeaderLength || source[ChannelsOffset] is not (RedGreenBlueLength or ImageSize.PixelBytes) || source[ColorSpaceOffset] > 1)
        {
            throw new InvalidDataException("Invalid QOI header.");
        }

        var width = BinaryPrimitives.ReadUInt32BigEndian(source[WidthOffset..]);
        var height = BinaryPrimitives.ReadUInt32BigEndian(source[HeightOffset..]);
        if (width > int.MaxValue || height > int.MaxValue)
        {
            throw new InvalidDataException("The QOI dimensions exceed the output span limit.");
        }

        var size = new ImageSize((int)width, (int)height);
        _ = size.RedGreenBlueAlphaByteCount;
        return size;
    }

    /// <summary>Decodes straight-alpha RGBA bytes in row order without colour conversion.</summary>
    /// <param name="source">The encoded image with a QOI signature.</param>
    /// <param name="destination">The output buffer, at least four bytes per pixel.</param>
    /// <param name="cancellationToken">Cancels pixel reconstruction.</param>
    /// <returns>The dimensions of the decoded image.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The output buffer is too small.</exception>
    /// <exception cref="InvalidDataException">The QOI image is invalid.</exception>
    internal static ImageSize Decode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var size = GetSize(source);
        var byteCount = size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, byteCount, nameof(destination));

        if (source.Length < HeaderLength + EndMarker.Length || !source[^EndMarker.Length..].SequenceEqual(EndMarker))
        {
            throw new InvalidDataException("The QOI end marker is missing or invalid.");
        }

        DecodePixels(source[HeaderLength..^EndMarker.Length], MemoryMarshal.Cast<byte, uint>(destination[..byteCount]), cancellationToken);
        return size;
    }

    /// <summary>Reconstructs pixels until the declared image is filled and checks that no chunk remains.</summary>
    /// <param name="source">The pixel chunks without the header or end marker.</param>
    /// <param name="output">The exact output region viewed as native-endian words.</param>
    /// <param name="cancellationToken">Cancels pixel reconstruction.</param>
    /// <exception cref="InvalidDataException">The chunks do not encode the declared number of pixels.</exception>
    private static void DecodePixels(ReadOnlySpan<byte> source, Span<uint> output, CancellationToken cancellationToken)
    {
        Span<uint> index = stackalloc uint[IndexLength];
        index.Clear();
        var pixel = QoiPixel.Initial;
        while (!output.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var tag = Take(ref source, 1)[0];
            var count = 1;
            if (tag is >= RunStart and < RedGreenBlueTag)
            {
                count += tag & ShortPayload;
            }
            else
            {
                pixel = ReadPixel(tag, pixel, index, ref source);
            }

            index[QoiPixel.Hash(pixel) & ShortPayload] = pixel;
            output = WritePixels(output, pixel, count);
        }

        if (!source.IsEmpty)
        {
            throw new InvalidDataException("The QOI image contains extra pixel chunks.");
        }
    }

    /// <summary>Reads the channels contributed by any chunk other than a run.</summary>
    /// <param name="tag">The leading byte of the chunk.</param>
    /// <param name="pixel">The previous pixel, packed with red in the low byte.</param>
    /// <param name="index">The running pixel table.</param>
    /// <param name="source">The unread chunk payload and remaining chunks.</param>
    /// <returns>The reconstructed pixel.</returns>
    private static uint ReadPixel(byte tag, uint pixel, scoped ReadOnlySpan<uint> index, ref ReadOnlySpan<byte> source) => tag switch
    {
        RedGreenBlueTag => QoiPixel.ReplaceRedGreenBlue(pixel, Take(ref source, RedGreenBlueLength)),
        RedGreenBlueAlphaTag => BinaryPrimitives.ReadUInt32LittleEndian(Take(ref source, ImageSize.PixelBytes)),
        < DifferenceStart => index[tag],
        < LumaStart => QoiPixel.ApplyDifference(pixel, tag),
        _ => QoiPixel.ApplyLuma(pixel, tag & ShortPayload, Take(ref source, 1)[0])
    };

    /// <summary>Writes a pixel or a run and advances the output span.</summary>
    /// <param name="output">The remaining output words.</param>
    /// <param name="pixel">The pixel with red in the low byte.</param>
    /// <param name="count">The number of copies to write.</param>
    /// <returns>The remaining unwritten output words.</returns>
    /// <exception cref="InvalidDataException">The run goes past the declared dimensions.</exception>
    private static Span<uint> WritePixels(Span<uint> output, uint pixel, int count)
    {
        var nativePixel = NativeWords.Reorder(pixel);
        if (count == 1)
        {
            output[0] = nativePixel;
            return output[1..];
        }

        if (count > output.Length)
        {
            throw new InvalidDataException("The QOI run goes past the end of the image.");
        }

        // Span.Fill uses SIMD for long runs and a scalar fill on other platforms.
        output[..count].Fill(nativePixel);
        return output[count..];
    }

    /// <summary>Consumes a bounded prefix of the encoded chunks.</summary>
    /// <param name="source">The unread source, advanced past the bytes on success.</param>
    /// <param name="count">The number of required bytes.</param>
    /// <returns>The requested chunk bytes.</returns>
    /// <exception cref="InvalidDataException">The pixel chunk is missing or truncated.</exception>
    private static ReadOnlySpan<byte> Take(ref ReadOnlySpan<byte> source, int count)
    {
        if (source.Length < count)
        {
            throw new InvalidDataException("The QOI image has missing or incomplete pixel chunks.");
        }

        var result = source[..count];
        source = source[count..];
        return result;
    }
}
