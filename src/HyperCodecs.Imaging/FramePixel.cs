// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>The shape of one frame pixel: red, green, blue then alpha, one byte each.</summary>
internal static class FramePixel
{
    /// <summary>The bytes in a pixel.</summary>
    internal const int Bytes = 4;

    /// <summary>The index of the alpha byte in a pixel.</summary>
    internal const int AlphaIndex = 3;

    /// <summary>Gets a shuffle that copies each pixel's alpha byte into all four of its bytes.</summary>
    internal static Vector128<byte> AlphaBroadcast
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Vector128.Create(0x03030303U, 0x07070707U, 0x0B0B0B0BU, 0x0F0F0F0FU).AsByte();
    }

    /// <summary>Gets a mask with every alpha byte set and every colour byte clear.</summary>
    internal static Vector128<byte> AlphaLanes
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Vector128.Create(0xFF000000U).AsByte();
    }

    /// <summary>Gets a shuffle that copies each of eight pixels' alpha byte into all four of its bytes.</summary>
    internal static Vector256<byte> AlphaBroadcast256
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Vector256.Create(0x03030303U, 0x07070707U, 0x0B0B0B0BU, 0x0F0F0F0FU, 0x13131313U, 0x17171717U, 0x1B1B1B1BU, 0x1F1F1F1FU).AsByte();
    }

    /// <summary>Gets a mask with every alpha byte of eight pixels set and every colour byte clear.</summary>
    internal static Vector256<byte> AlphaLanes256
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Vector256.Create(0xFF000000U).AsByte();
    }
}
