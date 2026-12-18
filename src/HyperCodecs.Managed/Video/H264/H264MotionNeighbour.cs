// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>What a neighbouring block holds for motion vector prediction.</summary>
/// <param name="Available">Whether the block is in the picture, in the slice and already decoded.</param>
/// <param name="ReferenceIndex">The block's reference index, or -1 when it is intra coded or not available.</param>
/// <param name="X">The block's horizontal motion vector.</param>
/// <param name="Y">The block's vertical motion vector.</param>
internal readonly record struct H264MotionNeighbour(bool Available, int ReferenceIndex, int X, int Y);
