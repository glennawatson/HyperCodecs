// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Png;

/// <summary>Selects Paeth predictors in the tie order defined by PNG (2003) section 9.4.</summary>
internal static class PngPaeth
{
    /// <summary>Chooses the nearest neighbour for widened samples.</summary>
    /// <param name="left">The widened left neighbours.</param>
    /// <param name="above">The widened upper neighbours.</param>
    /// <param name="corner">The widened upper-left neighbours.</param>
    /// <returns>The widened predictions.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<short> Select(Vector128<short> left, Vector128<short> above, Vector128<short> corner)
    {
        var leftDelta = above - corner;
        var aboveDelta = left - corner;
        var cornerDistance = Vector128.Abs(leftDelta + aboveDelta);
        var leftDistance = Vector128.Abs(leftDelta);
        var aboveDistance = Vector128.Abs(aboveDelta);
        var useLeft = Vector128.LessThanOrEqual(leftDistance, aboveDistance) & Vector128.LessThanOrEqual(leftDistance, cornerDistance);
        var useAbove = Vector128.LessThanOrEqual(aboveDistance, cornerDistance);
        return Vector128.ConditionalSelect(useLeft, left, Vector128.ConditionalSelect(useAbove, above, corner));
    }

    /// <summary>Chooses the nearest neighbour for one sample.</summary>
    /// <param name="left">The left neighbour.</param>
    /// <param name="above">The upper neighbour.</param>
    /// <param name="corner">The upper-left neighbour.</param>
    /// <returns>The predicted byte.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static byte Select(byte left, byte above, byte corner)
    {
        var leftDelta = above - corner;
        var aboveDelta = left - corner;
        var cornerDistance = Math.Abs(leftDelta + aboveDelta);
        var leftDistance = Math.Abs(leftDelta);
        var aboveDistance = Math.Abs(aboveDelta);
        if (leftDistance <= aboveDistance && leftDistance <= cornerDistance)
        {
            return left;
        }

        return aboveDistance <= cornerDistance ? above : corner;
    }
}
