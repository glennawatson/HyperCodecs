// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp8;

/// <summary>The three already-decoded macroblocks forming a motion context.</summary>
/// <param name="Above">The previously decoded values immediately above.</param>
/// <param name="Left">The previously decoded values to the left.</param>
/// <param name="Diagonal">The previously decoded values above and to the left.</param>
internal readonly record struct Vp8MotionNeighbors(Vp8MotionBlock Above, Vp8MotionBlock Left, Vp8MotionBlock Diagonal);
