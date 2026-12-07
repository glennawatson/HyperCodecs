// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Wmf;

/// <summary>A half-open WMF rectangle.</summary>
/// <param name="Left">The inclusive left edge.</param>
/// <param name="Top">The inclusive top edge.</param>
/// <param name="Right">The exclusive right edge.</param>
/// <param name="Bottom">The exclusive bottom edge.</param>
internal readonly record struct WmfBounds(int Left, int Top, int Right, int Bottom)
{
    /// <summary>Gets the horizontal extent.</summary>
    internal int Width => Right - Left;

    /// <summary>Gets the vertical extent.</summary>
    internal int Height => Bottom - Top;

    /// <summary>Gets a value indicating whether the rectangle has no area.</summary>
    internal bool IsEmpty => Right <= Left || Bottom <= Top;

    /// <summary>Returns the common area of this rectangle and another rectangle.</summary>
    /// <param name="other">The clipping rectangle.</param>
    /// <returns>The intersected rectangle.</returns>
    internal WmfBounds Intersect(WmfBounds other) => new(
        Math.Max(Left, other.Left),
        Math.Max(Top, other.Top),
        Math.Min(Right, other.Right),
        Math.Min(Bottom, other.Bottom));

    /// <summary>Expands the rectangle to contain one logical coordinate.</summary>
    /// <param name="point">The logical coordinate.</param>
    /// <returns>The expanded rectangle.</returns>
    internal WmfBounds Include(WmfPoint point) => new(
        Math.Min(Left, point.X),
        Math.Min(Top, point.Y),
        Math.Max(Right, point.X + 1),
        Math.Max(Bottom, point.Y + 1));
}
