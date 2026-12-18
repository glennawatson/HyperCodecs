// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>Where a window of a reference plane starts.</summary>
/// <param name="Left">The column of the window's first sample, which may be outside the plane.</param>
/// <param name="Top">The row of the window's first sample, which may be outside the plane.</param>
/// <param name="RowStep">The distance in rows between the rows of the window: 1 for a frame, 2 for one field of a frame.</param>
internal readonly record struct Mpeg4WindowOrigin(int Left, int Top, int RowStep);
