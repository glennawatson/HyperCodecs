// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>Pixels added to, or with negative values taken from, each edge of an image.</summary>
/// <param name="Left">The pixels at the left edge.</param>
/// <param name="Top">The pixels at the top edge.</param>
/// <param name="Right">The pixels at the right edge.</param>
/// <param name="Bottom">The pixels at the bottom edge.</param>
[DebuggerDisplay("ImageThickness {Left}, {Top}, {Right}, {Bottom}")]
public readonly record struct ImageThickness(int Left, int Top, int Right, int Bottom)
{
    /// <summary>Gets the same thickness on every edge.</summary>
    /// <param name="all">The pixels at each edge.</param>
    /// <returns>The thickness.</returns>
    public static ImageThickness Uniform(int all) => new(all, all, all, all);
}
