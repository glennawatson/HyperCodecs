// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Compat;

/// <summary>Extends integer bounds with a nonempty batch of samples.</summary>
internal static class SpanIntegerExtrema
{
    /// <summary>Updates the bounds using the SIMD reductions available on this framework.</summary>
    /// <typeparam name="T">A primitive integer sample type.</typeparam>
    /// <param name="source">The nonempty batch.</param>
    /// <param name="min">The current minimum.</param>
    /// <param name="max">The current maximum.</param>
    internal static void Include<T>(ReadOnlySpan<T> source, ref T min, ref T max)
        where T : unmanaged, IBinaryInteger<T>
    {
#if NET11_0_OR_GREATER
        min = T.Min(min, MemoryExtensions.Min(source));
        max = T.Max(max, MemoryExtensions.Max(source));
#else
        if (Vector.IsHardwareAccelerated && source.Length >= Vector<T>.Count)
        {
            source = IncludeVectors(source, ref min, ref max);
        }

        foreach (var sample in source)
        {
            min = T.Min(min, sample);
            max = T.Max(max, sample);
        }
#endif
    }

#if !NET11_0_OR_GREATER
    /// <summary>Reduces full vectors and leaves the remaining scalar samples to the caller.</summary>
    /// <typeparam name="T">The primitive integer sample type.</typeparam>
    /// <param name="source">The batch of samples.</param>
    /// <param name="min">The current minimum.</param>
    /// <param name="max">The current maximum.</param>
    /// <returns>The samples following the last full vector.</returns>
    private static ReadOnlySpan<T> IncludeVectors<T>(ReadOnlySpan<T> source, scoped ref T min, scoped ref T max)
        where T : unmanaged, IBinaryInteger<T>
    {
        var lower = new Vector<T>(min);
        var upper = new Vector<T>(max);
        var lanes = Vector<T>.Count;
        while (source.Length >= lanes)
        {
            var samples = new Vector<T>(source);
            lower = Vector.Min(lower, samples);
            upper = Vector.Max(upper, samples);
            source = source[lanes..];
        }

        for (var i = 0; i < lanes; i++)
        {
            min = T.Min(min, lower[i]);
            max = T.Max(max, upper[i]);
        }

        return source;
    }
#endif
}
