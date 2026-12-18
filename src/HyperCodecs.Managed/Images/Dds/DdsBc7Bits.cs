// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Dds;

/// <summary>Reads BC7 fields in least-significant-bit first order.</summary>
internal static class DdsBc7Bits
{
    /// <summary>Takes the next field and advances to the next bit.</summary>
    /// <param name="block">The remaining bits of the block.</param>
    /// <param name="width">The number of bits to consume.</param>
    /// <returns>The decoded unsigned value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Take(ref UInt128 block, int width)
    {
        var field = (int)(uint)block & ((1 << width) - 1);
        block >>= width;
        return field;
    }
}
