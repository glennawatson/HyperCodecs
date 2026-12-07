// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Svg;

/// <summary>The geometry at an open stroke endpoint.</summary>
internal enum SvgLineCap
{
    /// <summary>Ends at the final point, with no extension.</summary>
    Butt = 0,

    /// <summary>Ends with a semicircle.</summary>
    Round = 1,

    /// <summary>Extends by half the stroke width.</summary>
    Square = 2,
}
