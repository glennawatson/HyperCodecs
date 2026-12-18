// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Video.H263;

/// <summary>The inclusive rectangle of legal vectors for a macroblock in half-luma-pixel units.</summary>
/// <param name="Minimum">The minimum value on each axis.</param>
/// <param name="Maximum">The maximum value on each axis.</param>
internal readonly record struct H263MotionBounds(H263MotionVector Minimum, H263MotionVector Maximum)
{
    /// <summary>The maximum distance outside the picture in Annex D.1.1.</summary>
    private const int ReferenceBorder = 30;

    /// <summary>The component limit in half pixels at the smallest size tier.</summary>
    private const int CifLimit = 64;

    /// <summary>The maximum width at the smallest size tier.</summary>
    private const int CifWidth = 352;

    /// <summary>The maximum height at the smallest size tier.</summary>
    private const int CifHeight = 288;

    /// <summary>Finds the absolute component limits for a macroblock under extended Annex D.</summary>
    /// <param name="width">The reference picture width.</param>
    /// <param name="height">The reference picture height.</param>
    /// <param name="left">The current macroblock's left edge in pixels.</param>
    /// <param name="top">The current macroblock's top edge in pixels.</param>
    /// <param name="limited">Whether to apply Tables D.1 and D.2 in addition to the border limit.</param>
    /// <returns>The range permitted by the header and picture geometry.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static H263MotionBounds ForExtended(int width, int height, int left, int top, bool limited) =>
        ForExtended(width, height, left, top, H263Format.MacroblockSide, limited);

    /// <summary>Finds the absolute component limits for a luma prediction region.</summary>
    /// <param name="width">The reference picture width.</param>
    /// <param name="height">The reference picture height.</param>
    /// <param name="left">The region's left edge in pixels.</param>
    /// <param name="top">The region's top edge in pixels.</param>
    /// <param name="side">The width and height of the region.</param>
    /// <param name="limited">Whether Tables D.1 and D.2 impose additional limits.</param>
    /// <returns>The range permitted by the reference geometry.</returns>
    internal static H263MotionBounds ForExtended(int width, int height, int left, int top, int side, bool limited)
    {
        var horizontalLimit = limited ? LimitFor(width, CifWidth) : int.MaxValue;
        var verticalLimit = limited ? LimitFor(height, CifHeight) : int.MaxValue;
        return new(
            new(Math.Max(-(left << 1) - ReferenceBorder, -horizontalLimit), Math.Max(-(top << 1) - ReferenceBorder, -verticalLimit)),
            new(
                Math.Min(((width - left - side) << 1) + ReferenceBorder, horizontalLimit - 1),
                Math.Min(((height - top - side) << 1) + ReferenceBorder, verticalLimit - 1)));
    }

    /// <summary>Checks whether the vector points within both legal component intervals.</summary>
    /// <param name="vector">The vector to check.</param>
    /// <returns>Whether both components are legal.</returns>
    internal bool Contains(H263MotionVector vector) =>
        (uint)(vector.X - Minimum.X) <= (uint)(Maximum.X - Minimum.X)
        && (uint)(vector.Y - Minimum.Y) <= (uint)(Maximum.Y - Minimum.Y);

    /// <summary>Gets the component limit from the dimension's tier in Table D.1 or D.2.</summary>
    /// <param name="dimension">The reference picture width or height.</param>
    /// <param name="cif">The CIF size of the same dimension.</param>
    /// <returns>The absolute limit in half pixels.</returns>
    private static int LimitFor(int dimension, int cif) =>
        dimension <= cif ? CifLimit : CifLimit << (System.Numerics.BitOperations.Log2((uint)((dimension - 1) / cif)) + 1);
}
