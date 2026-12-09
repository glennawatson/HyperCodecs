// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks that streams in other chroma formats and bit depths decode like the reference decoder.</summary>
public sealed class H265FormatToolDecodeTests
{
    /// <summary>Checks that every picture has the samples the independent decoder gave.</summary>
    /// <param name="name">The name of the file and of its list of frame hashes, without the extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("h265-cov-10bit-amp")]
    [Arguments("h265-cov-10bit-lossless")]
    [Arguments("h265-cov-10bit-scaling")]
    [Arguments("h265-cov-10bit-tskip-dqp")]
    [Arguments("h265-cov-10bit-weighted")]
    [Arguments("h265-cov-422-lossless")]
    [Arguments("h265-cov-422-tskip")]
    [Arguments("h265-cov-422-weighted")]
    [Arguments("h265-cov-444-lossless")]
    [Arguments("h265-cov-444-tskip")]
    [Arguments("h265-cov-444-wide")]
    [Arguments("h265-cov-gray-dqp")]
    [Arguments("h265-cov-gray-lossless")]
    [Arguments("h265-cov-gray-weighted")]
    public Task Pictures_Fixture_MatchTheReferenceSampleForSample(string name) =>
        VideoFixtures.AssertPicturesMatchAsync(name);
}
