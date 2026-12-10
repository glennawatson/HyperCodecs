// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Imaging;

/// <summary>The shape along which a gradient's colours change.</summary>
public enum ImageGradientKind
{
    /// <summary>Colours change along a line from a start point to an end point.</summary>
    Linear = 0,

    /// <summary>Colours change outward from a centre to a radius.</summary>
    Radial = 1,

    /// <summary>Colours change around a centre, clockwise on screen from a starting angle.</summary>
    Conic = 2,
}
