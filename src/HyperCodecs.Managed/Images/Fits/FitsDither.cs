// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Fits;

/// <summary>The reproducible noise sequence from FITS Tiled Image Compression section 4.1 and appendix A.</summary>
internal static class FitsDither
{
    /// <summary>The number of entries before the sequence advances to the next starting offset.</summary>
    internal const int Length = 10_000;

    /// <summary>The multiplier in the Park-Miller generator.</summary>
    private const long Multiplier = 16_807;

    /// <summary>The number of entries usable as starting offsets.</summary>
    private const int StartRange = 500;

    /// <summary>The immutable random values prescribed by the convention.</summary>
    private static readonly float[] Values = Build();

    /// <summary>Starts the distinct sequence for one tile in the binary table.</summary>
    /// <param name="row">The zero-based table row.</param>
    /// <param name="seed">The one-based ZDITHER0 value.</param>
    /// <returns>The first sequence position.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static FitsDitherCursor Start(int row, int seed) => At((int)(((long)row + seed - 1) % Length));

    /// <summary>Finds the sequence start prescribed by one table entry.</summary>
    /// <param name="offset">The next entry used to choose a starting point.</param>
    /// <returns>The cursor at that starting point.</returns>
    internal static FitsDitherCursor At(int offset) => new(offset, (int)(Values[offset] * (double)StartRange));

    /// <summary>Gets the noise values remaining in the current run.</summary>
    /// <param name="index">The next value's index.</param>
    /// <returns>The remaining read-only noise values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ReadOnlySpan<float> Remaining(int index) => Values.AsSpan(index);

    /// <summary>Builds the prescribed single-precision values using exact integer recurrence.</summary>
    /// <returns>The completed immutable table.</returns>
    private static float[] Build()
    {
        var values = new float[Length];
        var seed = 1L;
        foreach (ref var value in values.AsSpan())
        {
            seed = (seed * Multiplier) % int.MaxValue;
            value = (float)(seed / (double)int.MaxValue);
        }

        return values;
    }
}
