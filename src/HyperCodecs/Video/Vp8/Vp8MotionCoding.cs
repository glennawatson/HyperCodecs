// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Webp;

namespace HyperCodecs.Video.Vp8;

/// <summary>RFC 6386 §17 coding and probability updates for motion-vector differentials.</summary>
internal static class Vp8MotionCoding
{
    /// <summary>The combined size of both motion component probability tables.</summary>
    internal const int TableSize = ComponentSize << 1;

    /// <summary>The number of probabilities for one motion component.</summary>
    private const int ComponentSize = 19;

    /// <summary>The first probability used by the short magnitude tree.</summary>
    private const int SmallOffset = 2;

    /// <summary>The first independently coded bit of a long magnitude.</summary>
    private const int LargeOffset = 9;

    /// <summary>The bits used to code half of a replacement probability.</summary>
    private const int UpdateBits = 7;

    /// <summary>The magnitude bit implicit when no higher bit is present.</summary>
    private const int ConditionalBit = 3;

    /// <summary>The highest bit of a long motion component.</summary>
    private const int LargestBit = 9;

    /// <summary>The mask for the magnitude bits above the conditionally coded bit.</summary>
    private const int HighMask = ~((1 << (ConditionalBit + 1)) - 1);

    /// <summary>Gets the fixed initial rows and columns probability tables.</summary>
    internal static ReadOnlySpan<byte> Defaults =>
    [
        0xA2, 0x80, 0xE1, 0x92, 0xAC, 0x93, 0xD6, 0x27, 0x9C, 0x80, 0x81, 0x84, 0x4B, 0x91, 0xB2, 0xCE, 0xEF, 0xFE, 0xFE,
        0xA4, 0x80, 0xCC, 0xAA, 0x77, 0xEB, 0x8C, 0xE6, 0xE4, 0x80, 0x82, 0x82, 0x4A, 0x94, 0xB4, 0xCB, 0xEC, 0xFE, 0xFE,
    ];

    /// <summary>Gets the fixed probabilities for updating each motion probability.</summary>
    private static ReadOnlySpan<byte> Updates =>
    [
        0xED, 0xF6, 0xFD, 0xFD, 0xFE, 0xFE, 0xFE, 0xFE, 0xFE, 0xFE, 0xFE, 0xFE, 0xFE, 0xFE, 0xFA, 0xFA, 0xFC, 0xFE, 0xFE,
        0xE7, 0xF3, 0xF5, 0xFD, 0xFE, 0xFE, 0xFE, 0xFE, 0xFE, 0xFE, 0xFE, 0xFE, 0xFE, 0xFE, 0xFB, 0xFB, 0xFE, 0xFE, 0xFE,
    ];

    /// <summary>Gets the tree used to read a short motion magnitude before its sign.</summary>
    private static ReadOnlySpan<sbyte> SmallTree => [0x02, 0x08, 0x04, 0x06, 0, -1, -0x02, -0x03, 0x0A, 0x0C, -0x04, -0x05, -0x06, -0x07];

    /// <summary>Applies the optional even-probability updates for both components.</summary>
    /// <param name="bits">The current position in the boolean-coded partition.</param>
    /// <param name="table">The motion or prediction probabilities in bitstream order.</param>
    internal static void Update(scoped ref Vp8Boolean bits, scoped Span<byte> table)
    {
        var updates = Updates;
        for (var index = 0; index < TableSize; index++)
        {
            if (bits.Read(updates[index]) == 0)
            {
                continue;
            }

            var value = bits.Literal(UpdateBits);
            table[index] = value == 0 ? (byte)1 : (byte)(value << 1);
        }
    }

    /// <summary>Reads the row before the column and converts quarter pixels to eighths.</summary>
    /// <param name="bits">The current position in the boolean-coded partition.</param>
    /// <param name="table">The motion or prediction probabilities in bitstream order.</param>
    /// <returns>The decoded values for the current frame or prediction unit.</returns>
    internal static Vp8MotionVector Read(scoped ref Vp8Boolean bits, scoped ReadOnlySpan<byte> table)
    {
        var y = ReadComponent(ref bits, table[..ComponentSize]);
        var x = ReadComponent(ref bits, table[ComponentSize..]);
        return new(x << 1, y << 1);
    }

    /// <summary>Reads the magnitude and sign of one motion component.</summary>
    /// <param name="bits">The current position in the boolean-coded partition.</param>
    /// <param name="table">The motion or prediction probabilities in bitstream order.</param>
    /// <returns>The signed motion component.</returns>
    private static int ReadComponent(scoped ref Vp8Boolean bits, scoped ReadOnlySpan<byte> table)
    {
        var magnitude = bits.Read(table[0]) == 0
            ? bits.Symbol(SmallTree, table[SmallOffset..LargeOffset], 0)
            : ReadLarge(ref bits, table[LargeOffset..]);
        return magnitude != 0 && bits.Read(table[1]) != 0 ? -magnitude : magnitude;
    }

    /// <summary>Reads the independently coded long motion magnitude.</summary>
    /// <param name="bits">The current position in the boolean-coded partition.</param>
    /// <param name="table">The motion or prediction probabilities in bitstream order.</param>
    /// <returns>The decoded unsigned long magnitude.</returns>
    private static int ReadLarge(scoped ref Vp8Boolean bits, scoped ReadOnlySpan<byte> table)
    {
        var magnitude = 0;
        for (var index = 0; index < ConditionalBit; index++)
        {
            magnitude |= bits.Read(table[index]) << index;
        }

        for (var index = LargestBit; index > ConditionalBit; index--)
        {
            magnitude |= bits.Read(table[index]) << index;
        }

        return (magnitude & HighMask) == 0 || bits.Read(table[ConditionalBit]) != 0 ? magnitude | (1 << ConditionalBit) : magnitude;
    }
}
