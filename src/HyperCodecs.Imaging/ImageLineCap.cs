// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Imaging;

/// <summary>How an open stroke's ends are drawn.</summary>
public enum ImageLineCap
{
    /// <summary>The stroke stops square at each end point.</summary>
    Butt = 0,

    /// <summary>A half circle as wide as the stroke rounds each end.</summary>
    Round = 1,

    /// <summary>The stroke continues square for half its width past each end point.</summary>
    Square = 2,
}
