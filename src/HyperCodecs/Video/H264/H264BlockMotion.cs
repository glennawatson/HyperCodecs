// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>The reference frames and vectors of a 4x4 block for both lists, as the deblocking filter compares them.</summary>
/// <param name="UniqueIdentifier0">The identity of the list 0 reference frame, or -1 when the block does not use list 0.</param>
/// <param name="Vector0">The list 0 vector.</param>
/// <param name="UniqueIdentifier1">The identity of the list 1 reference frame, or -1 when the block does not use list 1.</param>
/// <param name="Vector1">The list 1 vector.</param>
internal readonly record struct H264BlockMotion(int UniqueIdentifier0, MotionVector Vector0, int UniqueIdentifier1, MotionVector Vector1)
{
    /// <summary>Gets the number of vectors the block uses.</summary>
    internal int Count => (UniqueIdentifier0 >= 0 ? 1 : 0) + (UniqueIdentifier1 >= 0 ? 1 : 0);

    /// <summary>Gets the reference frame of the only vector of a block that uses one.</summary>
    internal int OnlyUniqueIdentifier => UniqueIdentifier0 >= 0 ? UniqueIdentifier0 : UniqueIdentifier1;

    /// <summary>Gets the only vector of a block that uses one.</summary>
    internal MotionVector OnlyVector => UniqueIdentifier0 >= 0 ? Vector0 : Vector1;
}
