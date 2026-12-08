// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Png;

/// <summary>The sample layout of a PNG image.</summary>
/// <param name="Size">The dimensions in pixels.</param>
/// <param name="Depth">The number of bits per sample.</param>
/// <param name="Color">The PNG colour type.</param>
/// <param name="Interlaced">Whether the scanlines use Adam7 ordering.</param>
internal readonly record struct PngHeader(ImageSize Size, int Depth, int Color, bool Interlaced)
{
    /// <summary>The greyscale colour type.</summary>
    internal const int Gray = 0;

    /// <summary>The truecolour colour type.</summary>
    internal const int RedGreenBlue = 2;

    /// <summary>The indexed colour type.</summary>
    internal const int Indexed = 3;

    /// <summary>The greyscale with alpha colour type.</summary>
    internal const int GrayAlpha = 4;

    /// <summary>The truecolour with alpha colour type.</summary>
    internal const int RedGreenBlueAlpha = 6;

    /// <summary>The number of bits in a byte.</summary>
    internal const int ByteBits = 8;

    /// <summary>The depth of a two-byte sample.</summary>
    internal const int WideDepth = 16;

    /// <summary>The length of the IHDR data.</summary>
    private const int HeaderLength = 13;

    /// <summary>Offsets in the IHDR data.</summary>
    private const int DepthOffset = 8;

    /// <summary>The offset of the colour type in IHDR.</summary>
    private const int ColorOffset = 9;

    /// <summary>The offset of the compression code in IHDR.</summary>
    private const int CompressionOffset = 10;

    /// <summary>The offset of the filter method in IHDR.</summary>
    private const int FilterOffset = 11;

    /// <summary>The offset of the interlace method in IHDR.</summary>
    private const int InterlaceOffset = 12;

    /// <summary>The number of channels in truecolour images without an alpha channel.</summary>
    private const int RedGreenBlueChannels = 3;

    /// <summary>The number of channels in grayscale images with an alpha channel.</summary>
    private const int GrayAlphaChannels = 2;

    /// <summary>Gets the number of channels per pixel.</summary>
    internal int Channels => Color switch
    {
        RedGreenBlue => RedGreenBlueChannels,
        GrayAlpha => GrayAlphaChannels,
        RedGreenBlueAlpha => ImageSize.PixelBytes,
        _ => 1,
    };

    /// <summary>Gets the number of bytes between samples for filtering.</summary>
    internal int FilterStride => ((Channels * Depth) + ByteBits - 1) / ByteBits;

    /// <summary>Reads and validates IHDR.</summary>
    /// <param name="data">The chunk data.</param>
    /// <returns>The image layout.</returns>
    /// <exception cref="InvalidDataException">The header has an invalid layout or dimensions.</exception>
    internal static PngHeader Read(ReadOnlySpan<byte> data)
    {
        if (data.Length != HeaderLength || data[CompressionOffset] != 0 || data[FilterOffset] != 0 || data[InterlaceOffset] > 1)
        {
            throw new InvalidDataException("Invalid PNG image header.");
        }

        var size = new ImageSize(BinaryPrimitives.ReadInt32BigEndian(data), BinaryPrimitives.ReadInt32BigEndian(data[sizeof(int)..]));
        if (size.Width <= 0 || size.Height <= 0 || !IsDepthValid(data[ColorOffset], data[DepthOffset]))
        {
            throw new InvalidDataException("Invalid PNG dimensions or sample layout.");
        }

        return new(size, data[DepthOffset], data[ColorOffset], data[InterlaceOffset] == 1);
    }

    /// <summary>Gets the packed data length of one scanline before its filter byte.</summary>
    /// <param name="width">The number of pixels in the scanline.</param>
    /// <returns>The number of bytes.</returns>
    internal long RowBytes(int width) => (((long)width * Channels * Depth) + ByteBits - 1) / ByteBits;

    /// <summary>Checks the bit depths allowed by the colour type.</summary>
    /// <param name="color">The colour type.</param>
    /// <param name="depth">The sample depth.</param>
    /// <returns>Whether the combination is valid.</returns>
    private static bool IsDepthValid(int color, int depth)
    {
        const int NarrowDepths = (1 << 1) | (1 << 0x2) | (1 << 0x4) | (1 << ByteBits);
        const int ByteOrWide = (1 << ByteBits) | (1 << WideDepth);

        // One bit mask of allowed depths for each colour type from zero to six; undefined types allow none.
        ReadOnlySpan<int> allowed = [NarrowDepths | (1 << WideDepth), 0, ByteOrWide, NarrowDepths, ByteOrWide, 0, ByteOrWide];
        return (uint)color < (uint)allowed.Length && (uint)depth <= WideDepth && ((allowed[color] >> depth) & 1) != 0;
    }
}
