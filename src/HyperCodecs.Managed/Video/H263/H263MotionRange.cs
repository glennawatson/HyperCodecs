// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>Interprets motion components in half-luma-pixel units under H.263 Table 14 and Annex D.2.</summary>
internal static class H263MotionRange
{
    /// <summary>The offset of a motion difference of zero in Table 14.</summary>
    internal const int DifferenceBias = 32;

    /// <summary>The difference between the largest and smallest components reachable from a single predictor.</summary>
    internal const int IntervalMask = 0x3F;

    /// <summary>Finds the smallest component that the predictor can reach in the selected mode.</summary>
    /// <param name="predictor">The predicted component.</param>
    /// <param name="mode">The picture's motion vector mode.</param>
    /// <returns>The inclusive lower bound.</returns>
    internal static int Minimum(int predictor, H263MotionMode mode)
    {
        if (mode != H263MotionMode.Unrestricted)
        {
            return -DifferenceBias;
        }

        if (predictor <= -DifferenceBias)
        {
            return -IntervalMask;
        }

        return predictor > DifferenceBias ? 0 : predictor - DifferenceBias;
    }

    /// <summary>Chooses the Table 14 representation that lands inside the permitted interval.</summary>
    /// <param name="value">The predictor plus the signed difference from the first column.</param>
    /// <param name="minimum">The smallest permitted component.</param>
    /// <returns>The component in the permitted interval.</returns>
    internal static int Wrap(int value, int minimum) => minimum + ((value - minimum) & IntervalMask);
}
