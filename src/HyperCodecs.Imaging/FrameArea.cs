// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>Limits rectangles to the pixels an image holds.</summary>
internal static class FrameArea
{
    /// <summary>Returns the part of a rectangle inside an image, or an empty rectangle when they do not overlap.</summary>
    /// <param name="area">The rectangle, which may run off any edge or have a negative size.</param>
    /// <param name="size">The image dimensions.</param>
    /// <returns>The clipped rectangle, with a zero width or height when nothing is left.</returns>
    internal static ImageRectangle Clip(ImageRectangle area, ImageSize size)
    {
        // Widen to 64 bits so a rectangle near int.MaxValue cannot wrap around while its edges are added.
        var left = Math.Max(0L, area.X);
        var top = Math.Max(0L, area.Y);
        var right = Math.Min((long)size.Width, (long)area.X + Math.Max(0, area.Width));
        var bottom = Math.Min((long)size.Height, (long)area.Y + Math.Max(0, area.Height));
        return right <= left || bottom <= top ? default : new((int)left, (int)top, (int)(right - left), (int)(bottom - top));
    }
}
