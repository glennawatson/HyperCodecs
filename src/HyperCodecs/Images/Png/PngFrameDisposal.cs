// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Png;

/// <summary>The canvas update applied after displaying a PNG animation frame.</summary>
public enum PngFrameDisposal
{
    /// <summary>Keeps the displayed canvas.</summary>
    Keep = 0,

    /// <summary>Clears the frame rectangle to transparent black.</summary>
    Background = 1,

    /// <summary>Restores the frame rectangle to its contents before display.</summary>
    Previous = 2,
}
