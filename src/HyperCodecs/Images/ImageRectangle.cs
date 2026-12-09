// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images;

/// <summary>A rectangle of pixels, measured from the top-left corner of an image.</summary>
/// <param name="X">The left edge.</param>
/// <param name="Y">The top edge.</param>
/// <param name="Width">The number of columns.</param>
/// <param name="Height">The number of rows.</param>
[DebuggerDisplay("({X}, {Y}) {Width} x {Height}")]
public readonly record struct ImageRectangle(int X, int Y, int Width, int Height)
{
    /// <summary>Gets a rectangle that covers a whole image.</summary>
    /// <param name="size">The image dimensions.</param>
    /// <returns>The rectangle at the origin with the image's dimensions.</returns>
    public static ImageRectangle Cover(ImageSize size) => new(0, 0, size.Width, size.Height);
}
