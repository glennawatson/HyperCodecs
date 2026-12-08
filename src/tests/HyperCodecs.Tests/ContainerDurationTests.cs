// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers;

namespace HyperCodecs.Tests;

/// <summary>Checks the conversion of a file's length in seconds.</summary>
public sealed class ContainerDurationTests
{
    /// <summary>A length that a file can state.</summary>
    private const double NinetySeconds = 90;

    /// <summary>Checks that zero and an ordinary length convert.</summary>
    /// <param name="seconds">The seconds.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0D)]
    [Arguments(NinetySeconds)]
    public async Task FromSeconds_Representable_Converts(double seconds) =>
        await Assert.That(ContainerDuration.FromSeconds(seconds)).IsEqualTo(TimeSpan.FromSeconds(seconds));

    /// <summary>Checks that a length that is not a number, negative or too long is a damaged file.</summary>
    /// <param name="seconds">The seconds.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(double.NaN)]
    [Arguments(-1D)]
    [Arguments(double.PositiveInfinity)]
    [Arguments(double.MaxValue)]
    public async Task FromSeconds_Unrepresentable_Throws(double seconds) =>
        await Assert.That(() => ContainerDuration.FromSeconds(seconds)).Throws<InvalidDataException>();

    /// <summary>Checks that the largest length a <see cref="TimeSpan"/> holds is refused, since converting it would round past the end.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FromSeconds_TimeSpanLimit_Throws() =>
        await Assert.That(static () => ContainerDuration.FromSeconds(TimeSpan.MaxValue.TotalSeconds)).Throws<InvalidDataException>();
}
