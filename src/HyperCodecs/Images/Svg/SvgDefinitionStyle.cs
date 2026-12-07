// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Xml;

namespace HyperCodecs.Images.Svg;

/// <summary>The inherited properties used by clip silhouettes and gradient stops.</summary>
/// <param name="Visible">Whether the definition inherits visible geometry.</param>
/// <param name="EvenOdd">Whether the clip silhouette inherits an even-odd winding rule.</param>
/// <param name="Color">The colour inherited by a gradient stop using currentColor.</param>
internal readonly record struct SvgDefinitionStyle(bool Visible, bool EvenOdd, SvgColor Color)
{
    /// <summary>Updates inherited properties from the current XML element.</summary>
    /// <param name="element">The reader at the element's start tag.</param>
    /// <returns>The presentation state for this element and its descendants.</returns>
    internal SvgDefinitionStyle Read(XmlReader element)
    {
        var visible = SvgGeometry.Presentation(element, "visibility").Trim() switch
        {
            "visible" => true,
            "hidden" or "collapse" => false,
            _ => Visible,
        };
        var evenOdd = SvgGeometry.Presentation(element, "clip-rule").Trim() switch
        {
            "evenodd" => true,
            "nonzero" => false,
            _ => EvenOdd,
        };
        var color = SvgColor.TryRead(SvgGeometry.Presentation(element, "color"), out var current) ? current : Color;
        return new(visible, evenOdd, color);
    }
}
