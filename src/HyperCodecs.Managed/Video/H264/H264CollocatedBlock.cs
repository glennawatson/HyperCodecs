// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>The motion of the co-located block in the first picture of list 1, which direct prediction works from.</summary>
/// <param name="Intra">Whether the block is intra coded, or otherwise has no motion.</param>
/// <param name="ReferenceIndex">The reference index the block used in its own picture.</param>
/// <param name="ReferenceUniqueIdentifier">The identity of the frame the block referred to.</param>
/// <param name="Vector">The block's motion vector.</param>
internal readonly record struct H264CollocatedBlock(bool Intra, int ReferenceIndex, int ReferenceUniqueIdentifier, MotionVector Vector);
