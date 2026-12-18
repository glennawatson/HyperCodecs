// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The four remote vectors that contribute to one 8x8 luma block.</summary>
/// <param name="Left">The vector supplying its left half.</param>
/// <param name="Above">The vector supplying its upper half.</param>
/// <param name="Right">The vector supplying its right half.</param>
/// <param name="Below">The vector supplying its lower half.</param>
internal readonly record struct H263LumaOverlap(H263MotionVector Left, H263MotionVector Above, H263MotionVector Right, H263MotionVector Below);
