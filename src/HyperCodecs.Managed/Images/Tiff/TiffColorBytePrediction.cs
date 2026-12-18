// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Tiff;

/// <summary>Restores independent red-green-blue and red-green-blue-alpha byte prefix sums (TIFF 6.0 section 14).</summary>
internal static class TiffColorBytePrediction
{
    /// <summary>A shuffle selector producing a zero byte.</summary>
    private const byte Zero = byte.MaxValue;

    /// <summary>Initial red-green-blue carry, retaining the leading pixel.</summary>
    private static readonly Vector128<byte> RedGreenBlueSeed = Vector128.Create((byte)0, 1, 0x02, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero);

    /// <summary>Initial red-green-blue-alpha carry, retaining the leading pixel.</summary>
    private static readonly Vector128<byte> RedGreenBlueAlphaSeed = Vector128.Create((byte)0, 1, 0x02, 0x03, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero);

    /// <summary>Advances each red-green-blue chain by one pixel.</summary>
    private static readonly Vector128<byte> RedGreenBlueOne = Vector128.Create(Zero, Zero, Zero, 0, 1, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C);

    /// <summary>Advances each red-green-blue chain by two pixels.</summary>
    private static readonly Vector128<byte> RedGreenBlueTwo = Vector128.Create(Zero, Zero, Zero, Zero, Zero, Zero, 0, 1, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09);

    /// <summary>Advances each red-green-blue chain by four pixels.</summary>
    private static readonly Vector128<byte> RedGreenBlueFour = Vector128.Create(Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, 0, 1, 0x02, 0x03);

    /// <summary>Advances each red-green-blue-alpha chain by one pixel.</summary>
    private static readonly Vector128<byte> RedGreenBlueAlphaOne = Vector128.Create(Zero, Zero, Zero, Zero, 0, 1, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B);

    /// <summary>Advances each red-green-blue-alpha chain by two pixels.</summary>
    private static readonly Vector128<byte> RedGreenBlueAlphaTwo = Vector128.Create(Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, 0, 1, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07);

    /// <summary>Selects the last three restored bytes as the next red-green-blue carry.</summary>
    private static readonly Vector128<byte> RedGreenBlueNext = Vector128.Create((byte)0x0D, 0x0E, 0x0F, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero);

    /// <summary>Selects the last four restored bytes as the next red-green-blue-alpha carry.</summary>
    private static readonly Vector128<byte> RedGreenBlueAlphaNext = Vector128.Create((byte)0x0C, 0x0D, 0x0E, 0x0F, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero, Zero);

    /// <summary>Restores complete blocks of byte differences modulo 256.</summary>
    /// <param name="row">One row of encoded differences.</param>
    /// <param name="channels">Three or four bytes per pixel.</param>
    /// <returns>The index of the first remaining difference.</returns>
    internal static int Reverse(Span<byte> row, int channels)
    {
        var redGreenBlue = channels == TiffRedGreenBlue8.Components;
        var one = redGreenBlue ? RedGreenBlueOne : RedGreenBlueAlphaOne;
        var two = redGreenBlue ? RedGreenBlueTwo : RedGreenBlueAlphaTwo;
        var next = redGreenBlue ? RedGreenBlueNext : RedGreenBlueAlphaNext;
        ref var start = ref MemoryMarshal.GetReference(row);
        var carry = Vector128.Shuffle(Vector128.LoadUnsafe(ref start), redGreenBlue ? RedGreenBlueSeed : RedGreenBlueAlphaSeed);
        var offset = channels;
        for (; offset <= row.Length - Vector128<byte>.Count; offset += Vector128<byte>.Count)
        {
            var prefix = Vector128.LoadUnsafe(ref start, (nuint)offset) + carry;
            prefix += Vector128.Shuffle(prefix, one);
            prefix += Vector128.Shuffle(prefix, two);
            if (redGreenBlue)
            {
                prefix += Vector128.Shuffle(prefix, RedGreenBlueFour);
            }

            carry = Vector128.Shuffle(prefix, next);
            prefix.StoreUnsafe(ref start, (nuint)offset);
        }

        return offset;
    }
}
