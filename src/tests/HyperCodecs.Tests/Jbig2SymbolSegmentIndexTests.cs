// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Verifies that the pooled JBIG2 segment index preserves lookups while it grows.</summary>
public sealed class Jbig2SymbolSegmentIndexTests
{
    /// <summary>Checks distinct keys, duplicate rejection, absent keys and reuse after releasing the index.</summary>
    /// <param name="token">Cancels generated checks.</param>
    [Test]
    public void TryAdd_GeneratedSegmentNumbers_MatchTheInsertionOrder(CancellationToken token)
    {
        const int Cases = 100;
        const int LargestCount = 173;
        Gen.Select(Gen.Int[0, LargestCount], Gen.Int, static (count, seed) => new Layout(count, (uint)seed))
            .Sample(layout => Check(layout, token), iter: Cases, threads: 1);
    }

    /// <summary>Checks that the two extreme keys are ordinary segment numbers, not sentinels.</summary>
    /// <param name="token">Cancels the check.</param>
    /// <returns>The allocation-independent lookup assertions.</returns>
    [Test]
    public async Task TryAdd_ZeroAndMaximumKeys_CanBeLookedUp(CancellationToken token)
    {
        const int Entries = 32;
        await Assert.That(Check(new(Entries, 0), token) && Check(new(Entries, uint.MaxValue), token)).IsTrue();
    }

    /// <summary>Checks one sequence of unique keys against the positions used to create them.</summary>
    /// <param name="layout">The key sequence size and starting number.</param>
    /// <param name="token">Cancels the check.</param>
    /// <returns>Whether every lookup and duplicate check agrees with the sequence.</returns>
    private static bool Check(Layout layout, CancellationToken token)
    {
        SymbolSegmentIndex<int> index = default;
        try
        {
            for (var position = 0; position < layout.Count; position++)
            {
                token.ThrowIfCancellationRequested();
                var key = GetKey(layout.Seed, position);
                if (!index.TryAdd(key, position) || index.TryAdd(key, -1))
                {
                    return false;
                }
            }

            if (index.TryGetValue(GetKey(layout.Seed, layout.Count), out _))
            {
                return false;
            }

            for (var reversePosition = layout.Count - 1; reversePosition >= 0; reversePosition--)
            {
                token.ThrowIfCancellationRequested();
                if (!index.TryGetValue(GetKey(layout.Seed, reversePosition), out var value) || value != reversePosition)
                {
                    return false;
                }
            }
        }
        finally
        {
            index.Release();
        }

        return !index.TryGetValue(layout.Seed, out _) && index.TryAdd(layout.Seed, 0);
    }

    /// <summary>Spreads sequential positions over distinct 32-bit segment numbers.</summary>
    /// <param name="seed">The first segment number.</param>
    /// <param name="index">The position of the key in the sequence.</param>
    /// <returns>A unique key within the sequence.</returns>
    private static uint GetKey(uint seed, int index)
    {
        const uint OddStride = 0x9E37_79B9;
        return unchecked(seed + ((uint)index * OddStride));
    }

    /// <summary>A generated sequence of distinct keys.</summary>
    /// <param name="Count">The number of keys to insert.</param>
    /// <param name="Seed">The first key.</param>
    private readonly record struct Layout(int Count, uint Seed);
}
