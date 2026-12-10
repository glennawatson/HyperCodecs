// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Numerics;

namespace HyperCodecs.Imaging;

/// <summary>
/// Where one destination row runs through the source, in source pixel coordinates with pixel centres at whole numbers: the point
/// under the first destination pixel's centre and the step to each next pixel.
/// </summary>
/// <param name="StartX">The source column under the first destination pixel.</param>
/// <param name="StartY">The source row under the first destination pixel.</param>
/// <param name="StepX">The source columns moved per destination pixel.</param>
/// <param name="StepY">The source rows moved per destination pixel.</param>
[DebuggerDisplay("TransformLine StartX {StartX}, StartY {StartY}, StepX {StepX}, StepY {StepY}")]
internal readonly record struct TransformLine(double StartX, double StartY, double StepX, double StepY)
{
    /// <summary>The centre of a pixel from its leading edge.</summary>
    private const double PixelCentre = 0.5;

    /// <summary>Gets the line of one destination row.</summary>
    /// <param name="inverse">The transform from destination to source coordinates.</param>
    /// <param name="row">The destination row.</param>
    /// <returns>The line.</returns>
    internal static TransformLine For(Matrix3x2 inverse, int row)
    {
        var y = row + PixelCentre;
        var x = (PixelCentre * inverse.M11) + (y * inverse.M21) + inverse.M31 - PixelCentre;
        var down = (PixelCentre * inverse.M12) + (y * inverse.M22) + inverse.M32 - PixelCentre;
        return new(x, down, inverse.M11, inverse.M12);
    }

    /// <summary>Gets the source point under a destination pixel.</summary>
    /// <param name="pixel">The destination pixel.</param>
    /// <returns>The source point.</returns>
    internal Vector2 At(int pixel) => new((float)(StartX + (pixel * StepX)), (float)(StartY + (pixel * StepY)));
}
