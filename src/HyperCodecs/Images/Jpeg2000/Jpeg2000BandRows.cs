// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Supplies dequantized native subband rows from bounded JPEG 2000 code-block workspaces (T.800 B.7 and E.1).</summary>
internal static class Jpeg2000BandRows
{
    /// <summary>Number of code-block rows kept for a subband when a wavelet's support crosses a boundary.</summary>
    private const int Window = 2;

    /// <summary>Measures and partitions the coefficient cache, reserving no samples for wholly empty bands.</summary>
    /// <param name="bands">The subband geometry.</param>
    /// <param name="blocks">The nonempty code-blocks in band-major row order.</param>
    /// <param name="cache">The cache table, with one entry for every band.</param>
    /// <returns>The amount of 32-bit coefficient storage to rent.</returns>
    /// <exception cref="InvalidDataException">The combined row caches cannot fit in an array.</exception>
    internal static int Prepare(ReadOnlySpan<Jpeg2000RowBlockIndexBand> bands, ReadOnlySpan<Jpeg2000RowBlockIndexEntry> blocks, Span<Jpeg2000BandRowCache> cache)
    {
        cache.Clear();
        var samples = 0L;
        for (var first = 0; first < blocks.Length;)
        {
            var band = Jpeg2000RowBlockIndex.BandOf(blocks[first].Key);
            var end = first + 1;
            while (end < blocks.Length && Jpeg2000RowBlockIndex.BandOf(blocks[end].Key) == band)
            {
                end++;
            }

            var geometry = bands[band];
            var extent = (long)geometry.Height + geometry.Inset;
            var slots = extent <= geometry.BlockHeight ? 1 : Window;
            var area = Math.Min(extent, geometry.BlockHeight) * geometry.Width;
            var next = samples + (area * slots);
            if (next > Array.MaxLength)
            {
                throw new InvalidDataException("The JPEG 2000 code-block row cache is too large.");
            }

            cache[band] = new((int)samples, (int)area, first, end, slots);
            samples = next;
            first = end;
        }

        return (int)samples;
    }
}
