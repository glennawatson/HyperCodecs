// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Tests that the CABAC context tables agree with the state transition tables they are built from.</summary>
public sealed class CabacTablesTests
{
    /// <summary>The number of context bytes: 64 states, each with two values of the more probable symbol.</summary>
    private const int Contexts = 128;

    /// <summary>The number of probability states.</summary>
    private const int States = 64;

    /// <summary>Checks that every context byte after the less probable symbol follows the transition table, and the more probable symbol swaps at state zero.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ContextAfterLeastProbableSymbol_EveryContext_FollowsTheTransitionTable()
    {
        var mismatches = 0;
        for (var context = 0; context < Contexts; context++)
        {
            var state = context >> 1;
            var symbol = context & 1;
            var expected = (CabacTables.TransitionLeastProbableSymbol[state] << 1) | (state == 0 ? 1 - symbol : symbol);
            mismatches += CabacTables.ContextAfterLeastProbableSymbol[context] == expected ? 0 : 1;
        }

        await Assert.That(CabacTables.TransitionLeastProbableSymbol.Length).IsEqualTo(States);
        await Assert.That(mismatches).IsEqualTo(0);
    }

    /// <summary>Checks that every context byte after the more probable symbol follows the transition table and keeps the symbol.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ContextAfterMostProbableSymbol_EveryContext_FollowsTheTransitionTable()
    {
        var mismatches = 0;
        for (var context = 0; context < Contexts; context++)
        {
            var expected = (CabacTables.TransitionMostProbableSymbol[context >> 1] << 1) | (context & 1);
            mismatches += CabacTables.ContextAfterMostProbableSymbol[context] == expected ? 0 : 1;
        }

        await Assert.That(mismatches).IsEqualTo(0);
    }
}
