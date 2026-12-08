// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>The motion direct prediction gives a 4x4 block.</summary>
/// <param name="Reference0">The list 0 reference index, or -1 when the block does not use list 0.</param>
/// <param name="Reference1">The list 1 reference index, or -1 when the block does not use list 1.</param>
/// <param name="MotionVector0">The list 0 motion vector.</param>
/// <param name="MotionVector1">The list 1 motion vector.</param>
internal readonly record struct H264DirectBlock(int Reference0, int Reference1, MotionVector MotionVector0, MotionVector MotionVector1);
