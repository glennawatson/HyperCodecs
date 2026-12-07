// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegLs;

/// <summary>The two spatial samples used for a run interruption.</summary>
/// <param name="Left">The value to the left, repeated throughout the preceding run.</param>
/// <param name="Above">The value in the previous row at the interruption column.</param>
internal readonly record struct JpegLsNeighbors(int Left, int Above);
