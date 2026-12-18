// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Svg;

/// <summary>The pixel range touched by transformed geometry.</summary>
/// <param name="Left">The first column to visit.</param>
/// <param name="Top">The first row to visit.</param>
/// <param name="Right">The exclusive column limit.</param>
/// <param name="Bottom">The exclusive row limit.</param>
internal readonly record struct SvgRasterSvgBounds(int Left, int Top, int Right, int Bottom);
