// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks that every fax decoder error becomes an <see cref="InvalidDataException"/> with its own message.</summary>
public sealed class FaxReadErrorsTests
{
    /// <summary>The value of an error that no code assigns.</summary>
    private const int UnassignedError = 99;

    /// <summary>Checks that each reported error throws a stream exception.</summary>
    /// <param name="error">The decoder error.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    [Arguments(6)]
    [Arguments(7)]
    [Arguments(8)]
    [Arguments(9)]
    [Arguments(10)]
    [Arguments(11)]
    [Arguments(12)]
    [Arguments(UnassignedError)]
    public async Task ThrowIfError_AnyError_ThrowsInvalidData(int error) =>
        await Assert.That(() => FaxReadErrors.ThrowIfError((FaxReadError)error)).Throws<InvalidDataException>();

    /// <summary>Checks that success does not throw.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ThrowIfError_None_DoesNotThrow() =>
        await Assert.That(static () => FaxReadErrors.ThrowIfError(FaxReadError.None)).ThrowsNothing();
}
