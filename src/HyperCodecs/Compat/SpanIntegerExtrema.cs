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
    /// <param name="minimum">The current minimum.</param>
    /// <param name="maximum">The current maximum.</param>
    internal static void Include<T>(ReadOnlySpan<T> source, ref T minimum, ref T maximum)
        where T : unmanaged, IBinaryInteger<T>
    {
#if NET11_0_OR_GREATER
        minimum = T.Min(minimum, MemoryExtensions.Min(source));
        maximum = T.Max(maximum, MemoryExtensions.Max(source));
#else
        if (Vector.IsHardwareAccelerated && source.Length >= Vector<T>.Count)
        {
            source = IncludeVectors(source, ref minimum, ref maximum);
        }

        foreach (var sample in source)
        {
            minimum = T.Min(minimum, sample);
            maximum = T.Max(maximum, sample);
        }
#endif
    }

#if !NET11_0_OR_GREATER
    /// <summary>Reduces full vectors and leaves the remaining scalar samples to the caller.</summary>
    /// <typeparam name="T">The primitive integer sample type.</typeparam>
    /// <param name="source">The batch of samples.</param>
    /// <param name="minimum">The current minimum.</param>
    /// <param name="maximum">The current maximum.</param>
    /// <returns>The samples following the last full vector.</returns>
    private static ReadOnlySpan<T> IncludeVectors<T>(ReadOnlySpan<T> source, scoped ref T minimum, scoped ref T maximum)
        where T : unmanaged, IBinaryInteger<T>
    {
        var lower = new Vector<T>(minimum);
        var upper = new Vector<T>(maximum);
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
            minimum = T.Min(minimum, lower[i]);
            maximum = T.Max(maximum, upper[i]);
        }

        return source;
    }
#endif
}
