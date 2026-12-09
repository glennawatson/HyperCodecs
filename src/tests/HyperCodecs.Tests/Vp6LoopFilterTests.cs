// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Vp6;

namespace HyperCodecs.Tests;

/// <summary>Checks the VP6 loop filter's bounding function against the reference decoder's table.</summary>
public sealed class Vp6LoopFilterTests
{
    /// <summary>The smallest filter input: (-1020 + 4) shifted right by three.</summary>
    private const int SmallestInput = -127;

    /// <summary>The largest filter input: (1020 + 4) shifted right by three.</summary>
    private const int LargestInput = 128;

    /// <summary>The table index of a zero input in the reference decoder.</summary>
    private const int TableCenter = 127;

    /// <summary>The length of the reference decoder's table.</summary>
    private const int TableLength = 256;

    /// <summary>Checks every input for every quantizer's limit.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Bound_EveryLimitAndInput_MatchesTheReferenceTable()
    {
        var mismatches = 0;
        foreach (var limit in Vp6Tables.LoopFilterLimits)
        {
            var table = ReferenceTable(limit);
            for (var input = SmallestInput; input <= LargestInput; input++)
            {
                if (Vp6LoopFilter.Bound(input, limit) != table[TableCenter + input])
                {
                    mismatches++;
                }
            }
        }

        await Assert.That(mismatches).IsEqualTo(0);
    }

    /// <summary>Builds the bounding table as the reference decoder's set-up function does.</summary>
    /// <param name="limit">The filter limit.</param>
    /// <returns>The table, with zero input at index 127.</returns>
    private static int[] ReferenceTable(int limit)
    {
        var table = new int[TableLength + 1];
        for (var input = 0; input < limit; input++)
        {
            table[TableCenter - input] = -input;
            table[TableCenter + input] = input;
        }

        var value = limit;
        for (var input = limit; input < LargestInput && value != 0; input++, value--)
        {
            table[TableCenter + input] = value;
            table[TableCenter - input] = -value;
        }

        if (value != 0)
        {
            table[TableCenter + LargestInput] = value;
        }

        return table;
    }
}
