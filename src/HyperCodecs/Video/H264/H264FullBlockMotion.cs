// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>The reference pictures and the place of the motion vectors of a 4x4 block, as the deblocking filter compares them.</summary>
/// <param name="First">The identity of the picture list 0 refers to, or -1 when the block does not use list 0.</param>
/// <param name="Second">The identity of the picture list 1 refers to, or -1 when the block does not use list 1.</param>
/// <param name="VectorIndex">The index of the horizontal component of the block's vector in each list's vector array.</param>
internal readonly record struct H264FullBlockMotion(int First, int Second, int VectorIndex)
{
    /// <summary>Gets the number of lists the block uses.</summary>
    internal int Count => (First >= 0 ? 1 : 0) + (Second >= 0 ? 1 : 0);

    /// <summary>Gets the picture of the one list a block that uses a single list refers to.</summary>
    internal int Only => First >= 0 ? First : Second;

    /// <summary>Gets the one list a block that uses a single list uses.</summary>
    internal int OnlyList => First >= 0 ? 0 : 1;
}
