// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>The plane and location of one decoded transform block.</summary>
/// <param name="Width">The packed plane width.</param>
/// <param name="Left">The first decoded column.</param>
/// <param name="Top">The first decoded row.</param>
internal readonly record struct MpegVideoBlockBounds(int Width, int Left, int Top);
