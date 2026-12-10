// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>Places a rectangle inside a larger space by an anchor.</summary>
public static class ImageAnchors
{
    /// <summary>Places content inside a space. Content larger than the space gets a negative offset, so the anchored part shows.</summary>
    /// <param name="content">The content's size.</param>
    /// <param name="space">The space's size.</param>
    /// <param name="anchor">Where the content sits.</param>
    /// <returns>The content's rectangle in the space.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The anchor is unknown.</exception>
    public static ImageRectangle Place(ImageSize content, ImageSize space, ImageAnchor anchor)
    {
        Check(anchor);
        return new(Offset(space.Width - content.Width, Column(anchor)), Offset(space.Height - content.Height, Row(anchor)), content.Width, content.Height);
    }

    /// <summary>Throws unless the anchor is known.</summary>
    /// <param name="anchor">The anchor.</param>
    /// <exception cref="ArgumentOutOfRangeException">The anchor is unknown.</exception>
    internal static void Check(ImageAnchor anchor)
    {
        if ((uint)anchor > (uint)ImageAnchor.BottomRight)
        {
            throw new ArgumentOutOfRangeException(nameof(anchor), anchor, "The anchor is not known.");
        }
    }

    /// <summary>Gets the offset of content along one axis: none, half the free space rounded toward negative infinity, or all of it.</summary>
    /// <param name="free">The free space, which may be negative when the content is larger.</param>
    /// <param name="side">Where the content sits on the axis.</param>
    /// <returns>The offset.</returns>
    internal static int Offset(int free, AnchorSide side) => side switch
    {
        AnchorSide.Start => 0,
        AnchorSide.Middle => free >> 1,
        _ => free,
    };

    /// <summary>Gets where the anchor sits across.</summary>
    /// <param name="anchor">The anchor.</param>
    /// <returns>The side.</returns>
    internal static AnchorSide Column(ImageAnchor anchor) => anchor switch
    {
        ImageAnchor.TopLeft or ImageAnchor.Left or ImageAnchor.BottomLeft => AnchorSide.Start,
        ImageAnchor.TopRight or ImageAnchor.Right or ImageAnchor.BottomRight => AnchorSide.End,
        _ => AnchorSide.Middle,
    };

    /// <summary>Gets where the anchor sits down.</summary>
    /// <param name="anchor">The anchor.</param>
    /// <returns>The side.</returns>
    internal static AnchorSide Row(ImageAnchor anchor) => anchor switch
    {
        ImageAnchor.TopLeft or ImageAnchor.Top or ImageAnchor.TopRight => AnchorSide.Start,
        ImageAnchor.BottomLeft or ImageAnchor.Bottom or ImageAnchor.BottomRight => AnchorSide.End,
        _ => AnchorSide.Middle,
    };
}
