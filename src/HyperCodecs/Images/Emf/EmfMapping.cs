// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Emf;

/// <summary>The recorded mapping from world coordinates through page coordinates to device pixels.</summary>
/// <param name="World">The world-to-page transform.</param>
/// <param name="WindowOrigin">The logical origin.</param>
/// <param name="ViewportOrigin">The device origin.</param>
/// <param name="WindowExtent">The logical scale denominator.</param>
/// <param name="ViewportExtent">The device scale numerator.</param>
/// <param name="Mode">The active map mode.</param>
internal readonly record struct EmfMapping(
    Matrix3x2 World,
    EmfPoint WindowOrigin,
    EmfPoint ViewportOrigin,
    EmfPoint WindowExtent,
    EmfPoint ViewportExtent,
    int Mode)
{
    /// <summary>The default one-to-one pixel map mode.</summary>
    internal const int Text = 1;

    /// <summary>The variable map mode with a common scale on both axes.</summary>
    internal const int Isotropic = 7;

    /// <summary>The variable map mode with independent scale on each axis.</summary>
    internal const int Anisotropic = 8;

    /// <summary>Gets the default transform and coordinate mapping.</summary>
    internal static EmfMapping Default => new(Matrix3x2.Identity, default, default, new(1, 1), new(1, 1), Text);

    /// <summary>Gets the effective device scale along each axis.</summary>
    internal EmfPoint Scale
    {
        get
        {
            if (Mode == Text)
            {
                return new(1, 1);
            }

            var x = ViewportExtent.X / WindowExtent.X;
            var y = ViewportExtent.Y / WindowExtent.Y;
            if (Mode == Isotropic)
            {
                var scale = Math.Min(Math.Abs(x), Math.Abs(y));
                return new(Math.CopySign(scale, x), Math.CopySign(scale, y));
            }

            return new(x, y);
        }
    }

    /// <summary>Maps a world coordinate into the output viewport.</summary>
    /// <param name="point">The logical coordinate.</param>
    /// <param name="origin">The recorded upper-left device coordinate.</param>
    /// <returns>The output-space coordinate.</returns>
    internal EmfPoint Map(EmfPoint point, EmfPoint origin)
    {
        var (x, y) = point;
        var pageX = (x * World.M11) + (y * World.M21) + World.M31;
        var pageY = (x * World.M12) + (y * World.M22) + World.M32;
        var (scaleX, scaleY) = Scale;
        return new(
            ((pageX - WindowOrigin.X) * scaleX) + ViewportOrigin.X - origin.X,
            ((pageY - WindowOrigin.Y) * scaleY) + ViewportOrigin.Y - origin.Y);
    }
}
