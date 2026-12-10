// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Imaging;

/// <summary>How overlapping parts of a path decide what is inside, as in SVG's <c>fill-rule</c>.</summary>
public enum ImageFillRule
{
    /// <summary>A point is inside when the path winds around it at all, counting each direction.</summary>
    NonZero = 0,

    /// <summary>A point is inside when a ray from it crosses the path an odd number of times, so overlaps make holes.</summary>
    EvenOdd = 1,
}
