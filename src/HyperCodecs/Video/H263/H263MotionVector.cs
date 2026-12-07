// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>A baseline H.263 displacement in half-pixel units.</summary>
/// <param name="X">The horizontal displacement.</param>
/// <param name="Y">The vertical displacement.</param>
internal readonly record struct H263MotionVector(int X, int Y);
