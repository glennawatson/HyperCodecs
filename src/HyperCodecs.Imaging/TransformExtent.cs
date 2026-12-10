// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Numerics;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>Where a transformed image lies: its top-left corner and the whole-pixel size that holds it.</summary>
/// <param name="Corner">The top-left corner of the transformed corners' bounding box.</param>
/// <param name="Size">The bounding box's size, rounded up.</param>
[DebuggerDisplay("TransformExtent Corner {Corner}, Size {Size}")]
internal readonly record struct TransformExtent(Vector2 Corner, ImageSize Size)
{
    /// <summary>The slack allowed before a side counts as the next pixel, so exact quarter turns do not gain a column.</summary>
    private const float EdgeSlack = 1e-3F;

    /// <summary>Gets the extent of a transformed size.</summary>
    /// <param name="size">The source size.</param>
    /// <param name="transform">The transform.</param>
    /// <returns>The extent.</returns>
    /// <exception cref="ArgumentException">The transform is not finite, or the result is too large for a frame.</exception>
    internal static TransformExtent Of(ImageSize size, Matrix3x2 transform)
    {
        var a = Vector2.Transform(Vector2.Zero, transform);
        var b = Vector2.Transform(new(size.Width, 0), transform);
        var c = Vector2.Transform(new(0, size.Height), transform);
        var d = Vector2.Transform(new(size.Width, size.Height), transform);
        var low = Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d));
        var span = Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d)) - low;
        if (!float.IsFinite(low.X + low.Y + span.X + span.Y) || span.X >= int.MaxValue || span.Y >= int.MaxValue)
        {
            throw new ArgumentException("The transformed image is not finite or is too large.", nameof(transform));
        }

        var width = Math.Max(1, (int)MathF.Ceiling(span.X - EdgeSlack));
        var height = Math.Max(1, (int)MathF.Ceiling(span.Y - EdgeSlack));
        return new(low, new(width, height));
    }
}
