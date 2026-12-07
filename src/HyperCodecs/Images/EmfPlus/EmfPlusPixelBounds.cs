// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.EmfPlus;

/// <summary>Clipped integer bounds, with the right and bottom indices excluded.</summary>
/// <param name="Left">The first candidate column.</param>
/// <param name="Top">The first candidate row.</param>
/// <param name="Right">The column after the last candidate.</param>
/// <param name="Bottom">The row after the last candidate.</param>
internal readonly record struct EmfPlusPixelBounds(int Left, int Top, int Right, int Bottom)
{
    /// <summary>Gets a value indicating whether the bounds contain no candidate pixels.</summary>
    internal bool IsEmpty => Left >= Right || Top >= Bottom;
}
