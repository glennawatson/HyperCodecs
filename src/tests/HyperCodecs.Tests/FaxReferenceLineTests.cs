// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks the pending changes used by T.6 vertical and pass coding.</summary>
public sealed class FaxReferenceLineTests
{
    /// <summary>Checks both lookup modes against a bit-by-bit reference in both bit polarities.</summary>
    /// <param name="cancellationToken">Cancels generation and scanning.</param>
    [Test]
    public void Find_GeneratedReferenceRows_UsesFirstOppositeChange(CancellationToken cancellationToken)
    {
        const int MaximumRowBytes = 33;
        const int Iterations = 256;
        Gen.SelectMany(Gen.Int[1, MaximumRowBytes], static length => Gen.Byte.Array[length]).Sample(
            row => MatchesChanges(row, false, cancellationToken) && MatchesChanges(row, true, cancellationToken),
            iter: Iterations,
            threads: 1);
    }

    /// <summary>Interleaves single and paired lookups as the coding position advances.</summary>
    /// <param name="row">The packed samples with arbitrary padding.</param>
    /// <param name="blackIsOne">Whether a set bit represents black.</param>
    /// <param name="token">Cancels scanning.</param>
    /// <returns>Whether the cached cursor agrees with the independent scan.</returns>
    private static bool MatchesChanges(byte[] row, bool blackIsOne, CancellationToken token)
    {
        var width = (row.Length * FaxBits.BitsPerByte) - (row[0] & FaxBits.ByteMask);
        var cursor = new FaxReferenceLine(row, width, blackIsOne, token);
        for (var position = -1; position < width; position++)
        {
            var black = (position & 1) == 0;
            if (cursor.GetFirstChange(position, black) != ReadReference(row, width, position, black, blackIsOne).First
                || cursor.GetChanges(position, !black) != ReadReference(row, width, position, !black, blackIsOne))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Walks individual reference samples from the next position to find both changes.</summary>
    /// <param name="row">The packed samples.</param>
    /// <param name="width">The number of samples to inspect.</param>
    /// <param name="position">The current coding position.</param>
    /// <param name="black">The current coding color.</param>
    /// <param name="blackIsOne">Whether a set bit in the reference represents black.</param>
    /// <returns>The required opposite-color change and the following change.</returns>
    private static FaxChanges ReadReference(byte[] row, int width, int position, bool black, bool blackIsOne)
    {
        var previous = position >= 0 && IsBlack(row, position, blackIsOne);
        var first = width;
        for (var index = position + 1; index < width; index++)
        {
            var current = IsBlack(row, index, blackIsOne);
            if (current == previous)
            {
                continue;
            }

            if (first < width)
            {
                return new(first, index);
            }

            if (current != black)
            {
                first = index;
            }

            previous = current;
        }

        return new(first, width);
    }

    /// <summary>Reads one sample without searching for a run.</summary>
    /// <param name="row">The packed samples.</param>
    /// <param name="position">The position of the sample.</param>
    /// <param name="blackIsOne">Whether a set bit represents black.</param>
    /// <returns>Whether the sample is black.</returns>
    private static bool IsBlack(byte[] row, int position, bool blackIsOne)
    {
        var shift = FaxBits.ByteMask - (position & FaxBits.ByteMask);
        var set = (row[position / FaxBits.BitsPerByte] & (1 << shift)) != 0;
        return set == blackIsOne;
    }
}
