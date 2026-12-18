// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.ScreenVideo;

/// <summary>The start of a Screen Video packet: the block and image sizes, and for version 2 the flags that say what comes before the blocks.</summary>
/// <param name="BlockWidth">The width of a block in pixels, a multiple of 16 from 16 to 256.</param>
/// <param name="BlockHeight">The height of a block in pixels, a multiple of 16 from 16 to 256.</param>
/// <param name="ImageWidth">The width of the picture in pixels.</param>
/// <param name="ImageHeight">The height of the picture in pixels.</param>
/// <param name="HasIntraFrameImage">Whether the blocks are followed by a second set of blocks that are applied over the key picture (version 2 only).</param>
/// <param name="HasPalette">Whether a palette block comes before the picture blocks (version 2 only).</param>
/// <param name="Length">The bytes the header takes.</param>
internal readonly record struct ScreenVideoHeader(int BlockWidth, int BlockHeight, int ImageWidth, int ImageHeight, bool HasIntraFrameImage, bool HasPalette, int Length)
{
    /// <summary>The bytes of the header of a version 1 packet.</summary>
    internal const int VersionOneLength = 4;

    /// <summary>The bytes of the header of a version 2 packet.</summary>
    internal const int VersionTwoLength = 5;

    /// <summary>The pixels that one step of the stored block size covers.</summary>
    private const int BlockUnit = 16;

    /// <summary>The bits of a stored block size.</summary>
    private const int BlockSizeBits = 12;

    /// <summary>The mask of a stored image size.</summary>
    private const int ImageSizeMask = (1 << BlockSizeBits) - 1;

    /// <summary>The bits of a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The flag that says a palette block is present.</summary>
    private const int PaletteFlag = 1;

    /// <summary>The flag that says a second set of blocks is present.</summary>
    private const int IntraFrameFlag = 2;

    /// <summary>Gets the number of block columns, counting a partial block at the right edge.</summary>
    internal int Columns => (ImageWidth + BlockWidth - 1) / BlockWidth;

    /// <summary>Gets the number of block rows, counting a partial block at the top edge.</summary>
    internal int Rows => (ImageHeight + BlockHeight - 1) / BlockHeight;

    /// <summary>Reads the header from the start of a packet.</summary>
    /// <param name="data">The packet.</param>
    /// <param name="isVersionTwo">Whether the packet is Screen Video version 2.</param>
    /// <returns>The header.</returns>
    /// <exception cref="InvalidDataException">The packet is too short or gives an image with no pixels.</exception>
    internal static ScreenVideoHeader Read(ReadOnlySpan<byte> data, bool isVersionTwo)
    {
        var length = isVersionTwo ? VersionTwoLength : VersionOneLength;
        if (data.Length < length)
        {
            throw new InvalidDataException("A Screen Video packet is too short for its header.");
        }

        var widths = (data[0] << ByteBits) | data[1];
        var heights = (data[2] << ByteBits) | data[3];
        var imageWidth = widths & ImageSizeMask;
        var imageHeight = heights & ImageSizeMask;
        if (imageWidth == 0 || imageHeight == 0)
        {
            throw new InvalidDataException("A Screen Video picture has no pixels.");
        }

        var flags = isVersionTwo ? data[VersionOneLength] : 0;
        return new(
            ((widths >> BlockSizeBits) + 1) * BlockUnit,
            ((heights >> BlockSizeBits) + 1) * BlockUnit,
            imageWidth,
            imageHeight,
            (flags & IntraFrameFlag) != 0,
            (flags & PaletteFlag) != 0,
            length);
    }
}
