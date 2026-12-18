// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Flac;

/// <summary>Reconstructs stereo from the 33-bit channel differences defined by RFC 9639 §4.2.</summary>
internal static class FlacWideStereo
{
    /// <summary>The left-side channel assignment.</summary>
    internal const int LeftSide = 8;

    /// <summary>The side-right channel assignment.</summary>
    internal const int SideRight = 9;

    /// <summary>The mid-side channel assignment.</summary>
    internal const int MidSide = 10;

    /// <summary>Reconstructs the independent left and right samples.</summary>
    /// <param name="side">The wide differences.</param>
    /// <param name="left">Receives the left channel and holds the encoded plane unless the side comes first.</param>
    /// <param name="right">Receives the right channel and holds the encoded plane when the side comes first.</param>
    /// <param name="assignment">The stored stereo assignment.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Restore(ReadOnlySpan<long> side, Span<int> left, Span<int> right, int assignment) =>
        Restore(side, left, right, assignment, Vector.IsHardwareAccelerated);

    /// <summary>Reconstructs the independent left and right samples.</summary>
    /// <param name="side">The wide differences.</param>
    /// <param name="left">Receives the left channel and holds the encoded plane unless the side comes first.</param>
    /// <param name="right">Receives the right channel and holds the encoded plane when the side comes first.</param>
    /// <param name="assignment">The stored stereo assignment.</param>
    /// <param name="vectors">Whether to restore whole groups with vectors before the scalar tail; tests pass both values.</param>
    internal static void Restore(ReadOnlySpan<long> side, Span<int> left, Span<int> right, int assignment, bool vectors)
    {
        var other = assignment == SideRight ? right : left;
        var index = vectors ? RestoreVectors(side, other, left, right, assignment) : 0;
        for (; index < side.Length; index++)
        {
            var difference = side[index];
            var value = other[index];
            var rightValue = assignment switch
            {
                LeftSide => value - difference,
                MidSide => value - (difference >> 1),
                _ => value,
            };
            left[index] = (int)(rightValue + difference);
            right[index] = (int)rightValue;
        }
    }

    /// <summary>Reconstructs stereo in groups of signed output words.</summary>
    /// <param name="side">The wide differences.</param>
    /// <param name="other">The narrow left, right or mid plane.</param>
    /// <param name="left">The output left channel.</param>
    /// <param name="right">The output right channel.</param>
    /// <param name="assignment">The stored stereo assignment.</param>
    /// <returns>The number of samples reconstructed in each plane.</returns>
    private static int RestoreVectors(ReadOnlySpan<long> side, ReadOnlySpan<int> other, Span<int> left, Span<int> right, int assignment)
    {
        var index = 0;
        var halfWidth = Vector<long>.Count;
        var width = Vector<int>.Count;
        for (; index <= side.Length - width; index += width)
        {
            var low = new Vector<long>(side[index..]);
            var high = new Vector<long>(side[(index + halfWidth)..]);
            var value = new Vector<int>(other[index..]);
            var difference = Vector.Narrow(low, high);

            // For mid-side, R = M - floor(S / 2). Halve the signed 33-bit difference before narrowing.
            var rightValues = assignment switch
            {
                LeftSide => value - difference,
                MidSide => value - Vector.Narrow(low >> 1, high >> 1),
                _ => value,
            };
            (rightValues + difference).CopyTo(left[index..]);
            rightValues.CopyTo(right[index..]);
        }

        return index;
    }
}
