// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Video.H263;

/// <summary>The visible and virtual luma dimensions used by Annex P.3.</summary>
/// <param name="Width">The visible luma width of the new reference.</param>
/// <param name="Height">The visible luma height of the new reference.</param>
/// <param name="VirtualWidth">The next power of two at or beyond the visible width.</param>
/// <param name="VirtualHeight">The next power of two at or beyond the visible height.</param>
internal readonly record struct H263WarpGrid(int Width, int Height, int VirtualWidth, int VirtualHeight)
{
    /// <summary>Creates the virtual luma grid for a visible picture size.</summary>
    /// <param name="format">The picture to be predicted.</param>
    /// <returns>The visible and virtual dimensions.</returns>
    internal static H263WarpGrid Create(H263Format format) => new(
        format.Width,
        format.Height,
        (int)BitOperations.RoundUpToPowerOf2((uint)format.Width),
        (int)BitOperations.RoundUpToPowerOf2((uint)format.Height));
}
