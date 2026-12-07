// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Png;

/// <summary>How a PNG animation frame updates its rectangle.</summary>
public enum PngFrameBlend
{
    /// <summary>Replaces all four channels.</summary>
    Source = 0,

    /// <summary>Composites the rectangle over the canvas using source alpha.</summary>
    Over = 1,
}
