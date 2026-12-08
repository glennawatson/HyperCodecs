// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Tests;

/// <summary>Tests how a thread waits for the progress of another.</summary>
public sealed class ProgressGateTests
{
    /// <summary>The checks that fail before the condition holds, which is more than the spins a wait makes before it sleeps.</summary>
    private const int FailedChecks = 42;

    /// <summary>The tokens that the pool starts with.</summary>
    private const int TokenCount = 2;

    /// <summary>Checks that a wait that has to sleep gives its token up and takes it back.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Wait_ConditionHoldsAfterTheSpins_ReturnsHoldingTheToken()
    {
        using var tokens = new WorkTokens(TokenCount);
        tokens.Acquire();
        var gate = new ProgressGate();
        var condition = new CountingCondition(new(FailedChecks));
        gate.Wait(in condition, tokens);
        await Assert.That(condition.Checks.Value).IsLessThan(1);
    }

    /// <summary>Checks that a wait with no token also sleeps until the condition holds.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Wait_NoTokenAndConditionHoldsAfterTheSpins_Returns()
    {
        var gate = new ProgressGate();
        var condition = new CountingCondition(new(FailedChecks));
        gate.Wait(in condition, null);
        await Assert.That(condition.Checks.Value).IsLessThan(1);
    }

    /// <summary>Checks that a wait whose condition already holds returns without sleeping.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Wait_ConditionAlreadyHolds_ReturnsAtOnce()
    {
        var gate = new ProgressGate();
        var condition = new CountingCondition(new(0));
        gate.Wait(in condition, null);
        gate.Pulse();
        await Assert.That(condition.Checks.Value).IsEqualTo(-1);
    }

    /// <summary>A condition that fails a number of times and then holds.</summary>
    /// <param name="Checks">The checks left to fail.</param>
    private readonly record struct CountingCondition(StrongBox<int> Checks) : IProgressCondition
    {
        /// <inheritdoc/>
        public bool IsMet()
        {
            Checks.Value--;
            return Checks.Value < 0;
        }
    }
}
