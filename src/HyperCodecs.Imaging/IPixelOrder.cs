// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>
/// How a pixel conversion orders the colour bytes it writes. Implementations are structs used as type arguments, so the JIT
/// compiles each conversion once per order with the rearrangement inlined and no branch in the loop.
/// </summary>
internal interface IPixelOrder
{
    /// <summary>Rearranges the bytes of eight pixels.</summary>
    /// <param name="pixels">The pixels.</param>
    /// <returns>The rearranged pixels; alpha stays the last byte of each.</returns>
    static abstract Vector256<byte> Arrange(Vector256<byte> pixels);

    /// <summary>Rearranges the bytes of four pixels.</summary>
    /// <param name="pixels">The pixels.</param>
    /// <returns>The rearranged pixels; alpha stays the last byte of each.</returns>
    static abstract Vector128<byte> Arrange(Vector128<byte> pixels);

    /// <summary>Gets where a colour byte of the source is written in the destination pixel.</summary>
    /// <param name="channel">The source colour byte, 0 to 2.</param>
    /// <returns>The destination byte, 0 to 2.</returns>
    static abstract int Place(int channel);
}
