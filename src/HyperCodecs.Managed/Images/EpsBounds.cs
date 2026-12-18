// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images;

/// <summary>The enclosing rectangle in default PostScript coordinates, measured in points.</summary>
/// <param name="Left">The lower-left x coordinate.</param>
/// <param name="Bottom">The lower-left y coordinate.</param>
/// <param name="Right">The upper-right x coordinate.</param>
/// <param name="Top">The upper-right y coordinate.</param>
[DebuggerDisplay("({Left}, {Bottom}) to ({Right}, {Top})")]
public readonly record struct EpsBounds(int Left, int Bottom, int Right, int Top)
{
    /// <summary>Gets the one-pixel-per-point raster dimensions.</summary>
    internal ImageSize RasterSize => new(checked(Right - Left), checked(Top - Bottom));
}
