// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks that H.265 streams made with a range of encoder options decode to the same samples as an independent decoder gave.</summary>
public sealed class H265EncoderOptionDecodeTests
{
    /// <summary>Checks that every picture has the samples the independent decoder gave.</summary>
    /// <param name="name">The name of the file and of its list of frame hashes, without the extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("h265-cov-amp-rect")]
    [Arguments("h265-cov-chroma-offsets")]
    [Arguments("h265-cov-constrained-p")]
    [Arguments("h265-cov-ctu64-mincu8")]
    [Arguments("h265-cov-deblock-wide")]
    [Arguments("h265-cov-interlaced-tff")]
    [Arguments("h265-cov-lossless-b")]
    [Arguments("h265-cov-merge1")]
    [Arguments("h265-cov-merge5-full")]
    [Arguments("h265-cov-no-deblock-b")]
    [Arguments("h265-cov-no-pyramid-bintra")]
    [Arguments("h265-cov-no-tmvp-b")]
    [Arguments("h265-cov-nosignhide-nostrong")]
    [Arguments("h265-cov-open-gop-b8")]
    [Arguments("h265-cov-qgsize16-aq")]
    [Arguments("h265-cov-qp-high")]
    [Arguments("h265-cov-qp-low")]
    [Arguments("h265-cov-radl")]
    [Arguments("h265-cov-rdoq3-psy")]
    [Arguments("h265-cov-ref16")]
    [Arguments("h265-cov-rskip")]
    [Arguments("h265-cov-sao-nondeblock")]
    [Arguments("h265-cov-sao-off")]
    [Arguments("h265-cov-scaling-default")]
    [Arguments("h265-cov-slice-max-cu")]
    [Arguments("h265-cov-slices4")]
    [Arguments("h265-cov-temporal-layers")]
    [Arguments("h265-cov-tskip-lossless-cu")]
    [Arguments("h265-cov-vui-all")]
    [Arguments("h265-cov-weighted-fade")]
    [Arguments("h265-cov-wpp-b")]
    public Task Pictures_Fixture_MatchTheReferenceSampleForSample(string name) =>
        VideoFixtures.AssertPicturesMatchAsync(name);
}
