// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Compat;

/// <summary>Reverses the order of four packed pixels without changing their bytes.</summary>
internal static class VectorReverse
{
    /// <summary>Reverses 32-bit lanes on the current runtime.</summary>
    /// <param name="pixels">The four pixels.</param>
    /// <returns>The pixels in reverse order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<uint> Pixels(Vector128<uint> pixels) =>
#if NET11_0_OR_GREATER
        Vector128.Reverse(pixels);
#else
        Vector128.Shuffle(pixels, Vector128.Create(0x03U, 0x02U, 0x01U, 0x00U));
#endif
}
