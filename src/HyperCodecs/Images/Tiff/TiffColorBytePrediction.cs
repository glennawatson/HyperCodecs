// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Tiff;

/// <summary>Restores independent RGB and RGBA byte prefix sums (TIFF 6.0 section 14).</summary>
internal static class TiffColorBytePrediction
{
    /// <summary>A shuffle selector producing a zero byte.</summary>
    private const byte Zero = byte.MaxValue;

    /// <summary>Initial RGB carry, retaining the leading pixel.</summary>
    private static readonly Vector128<byte> RgbSeed = Vector128.Create((byte)0, 1, 0x02, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero);

    /// <summary>Initial RGBA carry, retaining the leading pixel.</summary>
    private static readonly Vector128<byte> RgbaSeed = Vector128.Create((byte)0, 1, 0x02, 0x03, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero);

    /// <summary>Advances each RGB chain by one pixel.</summary>
    private static readonly Vector128<byte> RgbOne = Vector128.Create(Zero, Zero, Zero, 0, 1, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C);

    /// <summary>Advances each RGB chain by two pixels.</summary>
    private static readonly Vector128<byte> RgbTwo = Vector128.Create(Zero, Zero, Zero, Zero, Zero, Zero, 0, 1, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09);

    /// <summary>Advances each RGB chain by four pixels.</summary>
    private static readonly Vector128<byte> RgbFour = Vector128.Create(Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, 0, 1, 0x02, 0x03);

    /// <summary>Advances each RGBA chain by one pixel.</summary>
    private static readonly Vector128<byte> RgbaOne = Vector128.Create(Zero, Zero, Zero, Zero, 0, 1, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B);

    /// <summary>Advances each RGBA chain by two pixels.</summary>
    private static readonly Vector128<byte> RgbaTwo = Vector128.Create(Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, 0, 1, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07);

    /// <summary>Selects the last three restored bytes as the next RGB carry.</summary>
    private static readonly Vector128<byte> RgbNext = Vector128.Create((byte)0x0D, 0x0E, 0x0F, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero);

    /// <summary>Selects the last four restored bytes as the next RGBA carry.</summary>
    private static readonly Vector128<byte> RgbaNext = Vector128.Create((byte)0x0C, 0x0D, 0x0E, 0x0F, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero);

    /// <summary>Restores complete blocks of byte differences modulo 256.</summary>
    /// <param name="row">One row of encoded differences.</param>
    /// <param name="channels">Three or four bytes per pixel.</param>
    /// <returns>The index of the first remaining difference.</returns>
    internal static int Reverse(Span<byte> row, int channels)
    {
        var rgb = channels == TiffRgb8.Components;
        var one = rgb ? RgbOne : RgbaOne;
        var two = rgb ? RgbTwo : RgbaTwo;
        var next = rgb ? RgbNext : RgbaNext;
        ref var start = ref MemoryMarshal.GetReference(row);
        var carry = Vector128.Shuffle(Vector128.LoadUnsafe(ref start), rgb ? RgbSeed : RgbaSeed);
        var offset = channels;
        for (; offset <= row.Length - Vector128<byte>.Count; offset += Vector128<byte>.Count)
        {
            var prefix = Vector128.LoadUnsafe(ref start, (nuint)offset) + carry;
            prefix += Vector128.Shuffle(prefix, one);
            prefix += Vector128.Shuffle(prefix, two);
            if (rgb)
            {
                prefix += Vector128.Shuffle(prefix, RgbFour);
            }

            carry = Vector128.Shuffle(prefix, next);
            prefix.StoreUnsafe(ref start, (nuint)offset);
        }

        return offset;
    }
}
