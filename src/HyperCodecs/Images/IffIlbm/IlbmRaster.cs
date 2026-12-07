// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.IffIlbm;

/// <summary>The color and plane layout used by the row converter.</summary>
/// <param name="header">The validated bitmap header.</param>
/// <param name="colorMode">The interpretation of each pixel code.</param>
/// <param name="palette">The RGB triplets stored in the CMAP chunk.</param>
internal readonly ref struct IlbmRaster(IlbmHeader header, IlbmColorMode colorMode, ReadOnlySpan<byte> palette)
{
    /// <summary>Gets the bitmap header.</summary>
    internal IlbmHeader Header => header;

    /// <summary>Gets the interpretation of source color codes.</summary>
    internal IlbmColorMode ColorMode => colorMode;

    /// <summary>Gets the RGB triplets stored in the CMAP chunk.</summary>
    internal ReadOnlySpan<byte> Palette { get; } = palette;

    /// <summary>Gets the height in pixels.</summary>
    internal int Height => header.Size.Height;

    /// <summary>Gets the byte count for all stored planes in one row.</summary>
    internal int RowBytes => header.PlaneBytes * header.StoredPlanes;

    /// <summary>Gets the packed RGBA byte count for a row.</summary>
    internal int OutputStride => header.Size.Width * ImageSize.PixelBytes;
}
