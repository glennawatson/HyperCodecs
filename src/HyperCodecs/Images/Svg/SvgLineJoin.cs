// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Svg;

/// <summary>The geometry joining consecutive segments of a stroke.</summary>
internal enum SvgLineJoin
{
    /// <summary>Extends the outside edges to their intersection when the miter limit permits.</summary>
    Miter = 0,

    /// <summary>Rounds the corner to the half-width of the stroke.</summary>
    Round = 1,

    /// <summary>Connects the outside edges with a straight cut.</summary>
    Bevel = 2,
}
