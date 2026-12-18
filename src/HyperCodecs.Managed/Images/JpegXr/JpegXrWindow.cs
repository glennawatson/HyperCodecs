// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXr;

/// <summary>The visible image's origin in the extended macroblock grid.</summary>
/// <param name="Left">The number of padded columns before the left edge.</param>
/// <param name="Top">The number of padded rows above the top edge.</param>
/// <param name="Columns">The width of the padded image in macroblocks.</param>
/// <param name="Rows">The height of the padded image in macroblocks.</param>
internal readonly record struct JpegXrWindow(int Left, int Top, int Columns, int Rows)
{
    /// <summary>The width and height in pixels of each macroblock.</summary>
    internal const int MacroblockEdge = 16;

    /// <summary>Rounds the stored image up to complete macroblocks when no window is present.</summary>
    /// <param name="size">The visible dimensions in pixels.</param>
    /// <returns>The macroblock grid with no left or top padding.</returns>
    internal static JpegXrWindow Default(ImageSize size)
    {
        const int mask = MacroblockEdge - 1;
        return Create(size, 0, 0, -size.Width & mask, -size.Height & mask);
    }

    /// <summary>Validates and converts the extended size to whole macroblocks.</summary>
    /// <param name="size">The visible dimensions in pixels.</param>
    /// <param name="left">The left margin in pixels.</param>
    /// <param name="top">The top margin in pixels.</param>
    /// <param name="right">The right margin in pixels.</param>
    /// <param name="bottom">The bottom margin in pixels.</param>
    /// <returns>The padded grid and offsets to the visible image.</returns>
    /// <exception cref="InvalidDataException">The margins do not describe whole macroblocks.</exception>
    internal static JpegXrWindow Create(ImageSize size, int left, int top, int right, int bottom)
    {
        var width = (long)size.Width + left + right;
        var height = (long)size.Height + top + bottom;
        if (width % MacroblockEdge != 0 || height % MacroblockEdge != 0)
        {
            throw new InvalidDataException("The JPEG XR window does not align to the macroblock grid.");
        }

        return new(left, top, (int)(width / MacroblockEdge), (int)(height / MacroblockEdge));
    }
}
