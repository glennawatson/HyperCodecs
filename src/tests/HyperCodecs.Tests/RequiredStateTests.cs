// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks how a decoder object that is used before it has its state fails.</summary>
public sealed class RequiredStateTests
{
    /// <summary>Checks that a value that was set comes back as it is.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Value_WhenSet_GivesTheValue()
    {
        var value = new object();
        await Assert.That(RequiredState.Value(value)).IsSameReferenceAs(value);
    }

    /// <summary>Checks that a value that was never set is reported rather than dereferenced.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Value_WhenNotSet_Throws() =>
        await Assert.That(static () => RequiredState.Value<object>(null)).Throws<InvalidOperationException>();
}
