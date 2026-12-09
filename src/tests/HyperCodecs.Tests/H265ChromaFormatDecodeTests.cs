// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks formats.</summary>
public sealed class H265ChromaFormatDecodeTests
{
    /// <summary>Checks that every picture has the samples the independent decoder gave.</summary>
    /// <param name="name">The name of the file and of its list of frame hashes, without the extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("h265-cov-10bit")]
    [Arguments("h265-cov-gray")]
    [Arguments("h265-cov-yuv422")]
    [Arguments("h265-cov-yuv444")]
    public Task Pictures_Fixture_MatchTheReferenceSampleForSample(string name) =>
        VideoFixtures.AssertPicturesMatchAsync(name);
}
