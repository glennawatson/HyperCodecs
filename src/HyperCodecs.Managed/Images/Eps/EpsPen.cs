// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using HyperCodecs.Images.Svg;

namespace HyperCodecs.Images.Eps;

/// <summary>The paint and coordinate state of a PostScript path.</summary>
/// <param name="Transform">The map from user coordinates into PostScript points.</param>
/// <param name="Color">The packed RGB paint colour.</param>
/// <param name="Width">The stroke width in user units.</param>
/// <param name="MiterLimit">The limit on the length of a miter join.</param>
/// <param name="LineCap">The shape of an open path's stroke ends.</param>
/// <param name="LineJoin">The shape of the stroke joins.</param>
internal readonly record struct EpsPen(Matrix3x2 Transform, uint Color, float Width, float MiterLimit, SvgLineCap LineCap, SvgLineJoin LineJoin)
{
    /// <summary>The initial PostScript miter limit.</summary>
    private const int DefaultMiterLimit = 10;

    /// <summary>Gets the default PostScript paint and user space.</summary>
    internal static EpsPen Default => new(Matrix3x2.Identity, 0, 1, DefaultMiterLimit, SvgLineCap.Butt, SvgLineJoin.Miter);
}
