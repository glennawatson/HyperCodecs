// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Applies the reversible T.800 F.4.8 lifting steps at arbitrary tile origins.</summary>
internal static class Jpeg2000Forward53Grid
{
    /// <summary>Transforms a tile, respecting the reference-grid parity at each resolution.</summary>
    /// <param name="plane">The signed, level-shifted tile samples.</param>
    /// <param name="bounds">The tile rectangle in reference-grid coordinates.</param>
    /// <param name="levels">The number of decompositions.</param>
    /// <param name="scratch">Storage for the longest axis.</param>
    /// <param name="token">Cancels between transformed lines.</param>
    internal static void Decompose(Span<short> plane, Jpeg2000Bounds bounds, int levels, Span<short> scratch, CancellationToken token)
    {
        if (levels == 0)
        {
            return;
        }

        var (width, height) = bounds.Size;
        if (((bounds.Left | bounds.Top) & ((1UL << levels) - 1)) == 0 && Math.Max(width, height) <= Jpeg2000Encoder.TileSide)
        {
            Jpeg2000Forward53.Decompose(plane, bounds.Size, levels, token);
            return;
        }

        Jpeg2000ForwardLines.Decompose(plane, bounds, levels, scratch, token);
    }

    /// <summary>Predicts the odd phase and updates the even phase with whole-sample symmetric edges.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="low">The low-pass phase.</param>
    /// <param name="high">The high-pass phase.</param>
    /// <param name="phase">The position of the first even sample.</param>
    internal static void Lift<T>(Span<T> low, Span<T> high, int phase)
        where T : unmanaged, INumber<T>
    {
        for (var index = 0; index < high.Length; index++)
        {
            var left = low[Math.Max(0, index - phase)];
            var right = low[Math.Min(low.Length - 1, index + 1 - phase)];
            high[index] -= T.CreateTruncating((long.CreateTruncating(left) + long.CreateTruncating(right)) >> 1);
        }

        const int UpdateShift = 2;
        const int UpdateBias = 2;
        for (var index = 0; index < low.Length; index++)
        {
            var left = high[Math.Max(0, index + phase - 1)];
            var right = high[Math.Min(high.Length - 1, index + phase)];
            low[index] += T.CreateTruncating((long.CreateTruncating(left) + long.CreateTruncating(right) + UpdateBias) >> UpdateShift);
        }
    }
}
