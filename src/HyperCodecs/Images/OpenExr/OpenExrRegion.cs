// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.OpenExr;

/// <summary>The rectangle covered by one scanline or tile chunk, relative to the data window.</summary>
/// <param name="X">The first output column.</param>
/// <param name="Y">The first output row.</param>
/// <param name="Width">The number of columns in this chunk.</param>
/// <param name="Height">The number of rows in this chunk.</param>
internal readonly record struct OpenExrRegion(int X, int Y, int Width, int Height);
