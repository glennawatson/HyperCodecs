// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>Swaps the first and third byte of each pixel, turning RGBA into BGRA and back.</summary>
[DebuggerDisplay("SwappedRedBlue")]
internal readonly record struct SwappedRedBlue : IPixelOrder
{
    /// <summary>The colour byte that trades places with the first.</summary>
    private const int Third = 2;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<byte> Arrange(Vector256<byte> pixels) =>
        Vector256.Shuffle(pixels, Vector256.Create(0x03000102U, 0x07040506U, 0x0B08090AU, 0x0F0C0D0EU, 0x13101112U, 0x17141516U, 0x1B18191AU, 0x1F1C1D1EU).AsByte());

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<byte> Arrange(Vector128<byte> pixels) =>
        Vector128.Shuffle(pixels, Vector128.Create(0x03000102U, 0x07040506U, 0x0B08090AU, 0x0F0C0D0EU).AsByte());

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Place(int channel) => Third - channel;
}
