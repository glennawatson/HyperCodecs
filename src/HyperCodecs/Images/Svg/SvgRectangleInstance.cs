// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Svg;

/// <summary>A sharp SVG rectangle prepared in its fixed same-document use shadow tree.</summary>
/// <param name="Viewport">The enclosing coordinate dimensions used to resolve percentages.</param>
/// <param name="InheritedStyle">The style inherited from the use element.</param>
/// <param name="Style">The resolved rectangle presentation.</param>
/// <param name="Rectangle">The analytical rectangle in source coordinates.</param>
/// <param name="PathLength">The optional author's path length for dash calibration.</param>
/// <param name="Transform">The rectangle's local transform.</param>
/// <param name="Group">The optional enclosing group's local transform.</param>
internal readonly record struct SvgRectangleInstance(
    SvgViewBox Viewport,
    SvgStyle InheritedStyle,
    SvgStyle Style,
    SvgViewBox Rectangle,
    float PathLength,
    Matrix3x2 Transform,
    Matrix3x2? Group)
{
    /// <summary>Paints the prepared rectangle using the use element's current transform and clipping.</summary>
    /// <param name="inherited">The user space at this instance.</param>
    /// <param name="surface">The render destination and cancellation token.</param>
    /// <param name="context">The document reference and work limits.</param>
    internal void Draw(in SvgFrame inherited, SvgSurface surface, scoped ref SvgSceneContext context)
    {
        surface.CancellationToken.ThrowIfCancellationRequested();
        context.Visit();
        var transform = inherited.Transform;
        if (Group is { } group)
        {
            context.Visit();
            transform = group * transform;
        }

        var shape = new SvgShape(null, Rectangle) { PathLength = PathLength };
        SvgRaster.Draw(shape, inherited with { Transform = Transform * transform, Style = Style }, surface, ref context);
    }
}
