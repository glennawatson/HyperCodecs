// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Av1;

/// <summary>An integer displacement from a decoded sample to its reference.</summary>
/// <param name="X">The horizontal displacement in pixels.</param>
/// <param name="Y">The vertical displacement in pixels.</param>
internal readonly record struct Av1MotionVector(int X, int Y);
