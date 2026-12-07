// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Svg;

/// <summary>The X and Y lanes of a two-by-two pixel sample pattern.</summary>
/// <param name="X">The horizontal sample positions.</param>
/// <param name="Y">The vertical sample positions.</param>
internal readonly record struct SvgSamples(Vector128<float> X, Vector128<float> Y)
{
    /// <summary>The bit mask for all four coverage samples.</summary>
    internal const uint AllLanes = 0xF;

    /// <summary>The location of a pixel's first sample along either axis.</summary>
    private const float Near = 0.25F;

    /// <summary>The location of a pixel's second sample along either axis.</summary>
    private const float Far = 0.75F;

    /// <summary>Gets the four device-space samples of one pixel.</summary>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The four positions within the selected pixel.</returns>
    internal static SvgSamples Pixel(int x, int y) =>
        new(Vector128.Create(x + Near, x + Far, x + Near, x + Far), Vector128.Create(y + Near, y + Near, y + Far, y + Far));

    /// <summary>Transforms all subpixel locations together.</summary>
    /// <param name="transform">The affine map into the target space.</param>
    /// <returns>The transformed sample positions.</returns>
    internal SvgSamples Transform(Matrix3x2 transform) =>
        new(
            (X * transform.M11) + (Y * transform.M21) + Vector128.Create(transform.M31),
            (X * transform.M12) + (Y * transform.M22) + Vector128.Create(transform.M32));

    /// <summary>Gets the lane mask for samples inside a half-open viewport.</summary>
    /// <param name="box">The viewport in the sample coordinate system.</param>
    /// <returns>One set bit for each sample inside the box.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal uint Inside(SvgViewBox box) => Inside(new(box.X, box.Y), new(box.X + box.Width, box.Y + box.Height));

    /// <summary>Gets the lane mask inside half-open edges without reconstructing them from extents.</summary>
    /// <param name="minimum">The included left and top edges.</param>
    /// <param name="maximum">The excluded right and bottom edges.</param>
    /// <returns>One set bit for each sample between the edges.</returns>
    internal uint Inside(Vector2 minimum, Vector2 maximum)
    {
        var x = Vector128.GreaterThanOrEqual(X, Vector128.Create(minimum.X)) & Vector128.LessThan(X, Vector128.Create(maximum.X));
        var y = Vector128.GreaterThanOrEqual(Y, Vector128.Create(minimum.Y)) & Vector128.LessThan(Y, Vector128.Create(maximum.Y));
        return (x & y).ExtractMostSignificantBits();
    }
}
