// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Checks the picture number arithmetic of reference list modification and the cache of list arrays in the fast engine.</summary>
public sealed class H264ReferenceListArithmeticTests
{
    /// <summary>The indicator of a command that subtracts from the picture number.</summary>
    private const int Subtract = 0;

    /// <summary>The indicator of a command that adds to the picture number.</summary>
    private const int Add = 1;

    /// <summary>The range of picture numbers.</summary>
    private const int Range = 16;

    /// <summary>The number of arrays the test cache keeps.</summary>
    private const int CacheLength = 4;

    /// <summary>Checks that a command moves the picture number and wraps it into range.</summary>
    /// <param name="indicator">Whether the command subtracts or adds.</param>
    /// <param name="predicted">The predicted picture number.</param>
    /// <param name="valueMinusOne">The command's value, which is one less than the step.</param>
    /// <param name="expected">The new picture number.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Subtract, 5, 0, 4)]
    [Arguments(Subtract, 0, 0, Range - 1)]
    [Arguments(Add, 5, 0, 6)]
    [Arguments(Add, Range - 1, 0, 0)]
    public async Task StepPictureNumber_MovesAndWraps(int indicator, int predicted, int valueMinusOne, int expected) =>
        await Assert.That(H264DecodedPictureBuffer.StepPictureNumber(predicted, new(indicator, valueMinusOne), Range)).IsEqualTo(expected);

    /// <summary>Checks that an array of a length inside the cache is made once, and that one beyond it is made each time.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Cached_KeepsArraysInsideTheCacheOnly()
    {
        var cache = new int[CacheLength][];
        var inside = H264DecodedPictureBuffer.Cached(cache, 1);
        await Assert.That(H264DecodedPictureBuffer.Cached(cache, 1)).IsSameReferenceAs(inside);
        var beyond = H264DecodedPictureBuffer.Cached(cache, CacheLength);
        await Assert.That(beyond.Length).IsEqualTo(CacheLength);
        await Assert.That(H264DecodedPictureBuffer.Cached(cache, CacheLength)).IsNotSameReferenceAs(beyond);
    }
}
