// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp8;

/// <summary>The reference, representative vector and mode consulted by adjacent macroblocks.</summary>
/// <param name="Reference">The prediction source.</param>
/// <param name="Vector">The vector of the bottom-right luma block.</param>
/// <param name="Mode">The inter prediction alternative.</param>
internal readonly record struct Vp8MotionBlock(Vp8Reference Reference, Vp8MotionVector Vector, Vp8InterMode Mode);
