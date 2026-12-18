// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Video.Ffv1;

/// <summary>Shares the adaptive Golomb-Rice model defined by RFC 9043 §3.8.2.</summary>
internal static class Ffv1RiceModel
{
    /// <summary>The number of zero prefix bits reserved for an escaped code.</summary>
    internal const int EscapePrefix = 12;

    /// <summary>The constant added to the explicit value of an escaped code.</summary>
    internal const int EscapeOffset = EscapePrefix - 1;

    /// <summary>The bit depth of the sample and the escape suffix.</summary>
    internal const int SampleBits = 8;

    /// <summary>How many observations elapse before rescaling starts.</summary>
    private const int RescaleCount = 128;

    /// <summary>The shift that replicates the sign bit of a 32-bit value.</summary>
    private const int SignShift = (sizeof(int) * SampleBits) - 1;

    /// <summary>Gets the run length exponents from RFC 9043 §3.8.2.2.1.</summary>
    internal static ReadOnlySpan<byte> RunExponents =>
    [
        0x00, 0x00, 0x00, 0x00, 0x01, 0x01, 0x01, 0x01,
        0x02, 0x02, 0x02, 0x02, 0x03, 0x03, 0x03, 0x03,
        0x04, 0x04, 0x05, 0x05, 0x06, 0x06, 0x07, 0x07,
        0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F,
        0x10, 0x11, 0x12, 0x13, 0x14, 0x15, 0x16, 0x17, 0x18,
    ];

    /// <summary>Finds the smallest suffix width whose scaled count reaches the accumulated error.</summary>
    /// <param name="error">The context's accumulated absolute error.</param>
    /// <param name="count">The context's positive observation count.</param>
    /// <returns>The number of suffix bits.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Order(int error, int count)
    {
        var order = Math.Max(0, BitOperations.Log2((uint)error) - BitOperations.Log2((uint)count));
        return (count << order) < error ? order + 1 : order;
    }

    /// <summary>Reflects the level about the half-integer origin when the context has negative drift.</summary>
    /// <param name="value">The level before or after the reversible reflection.</param>
    /// <param name="drift">The context's accumulated signed error.</param>
    /// <param name="count">The context's observation count.</param>
    /// <returns>The level with its drift sign applied.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int ApplySign(int value, int drift, int count) => value ^ (((drift << 1) + count) >> SignShift);

    /// <summary>Maps a signed level to the corresponding unsigned Rice code.</summary>
    /// <param name="value">The signed level.</param>
    /// <returns>The folded level.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint Fold(int value) => (uint)((value << 1) ^ (value >> SignShift));

    /// <summary>Applies rescaling and mean adaptation after a level.</summary>
    /// <param name="error">The accumulated absolute error including the new sample.</param>
    /// <param name="drift">The accumulated drift including the new sample.</param>
    /// <param name="bias">The context's previous bias.</param>
    /// <param name="count">The context's previous count.</param>
    /// <returns>The updated context.</returns>
    internal static Ffv1RiceState Advance(int error, int drift, int bias, int count)
    {
        var shift = count == RescaleCount ? 1 : 0;
        error >>= shift;
        drift >>= shift;
        count = (count >> shift) + 1;
        if (drift <= -count)
        {
            return new(error, Math.Max(drift + count, 1 - count), Math.Max(sbyte.MinValue, bias - 1), count);
        }

        return drift > 0
            ? new(error, Math.Min(drift - count, 0), Math.Min(sbyte.MaxValue, bias + 1), count)
            : new(error, drift, bias, count);
    }
}
