// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Pict;

/// <summary>A QuickDraw rectangle with exclusive bottom and right edges.</summary>
/// <param name="Top">The first row.</param>
/// <param name="Left">The first column.</param>
/// <param name="Bottom">The row after the rectangle.</param>
/// <param name="Right">The column after the rectangle.</param>
internal readonly record struct PictRectangle(int Top, int Left, int Bottom, int Right)
{
    /// <summary>Gets the signed horizontal extent.</summary>
    internal int Width => Right - Left;

    /// <summary>Gets the signed vertical extent.</summary>
    internal int Height => Bottom - Top;

    /// <summary>Gets a value indicating whether the rectangle covers no pixels.</summary>
    internal bool IsEmpty => Width <= 0 || Height <= 0;

    /// <summary>Intersects two rectangles without normalizing empty bounds.</summary>
    /// <param name="other">The second rectangle in the same coordinate space.</param>
    /// <returns>The overlapping bounds, which can be empty.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal PictRectangle Intersect(PictRectangle other) =>
        new(Math.Max(Top, other.Top), Math.Max(Left, other.Left), Math.Min(Bottom, other.Bottom), Math.Min(Right, other.Right));

    /// <summary>Moves both edges inward along each axis.</summary>
    /// <param name="vertical">The inset of the top and bottom edges.</param>
    /// <param name="horizontal">The inset of the left and right edges.</param>
    /// <returns>The inset rectangle, which can be empty.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal PictRectangle Inset(int vertical, int horizontal) =>
        new(Top + vertical, Left + horizontal, Bottom - vertical, Right - horizontal);
}
