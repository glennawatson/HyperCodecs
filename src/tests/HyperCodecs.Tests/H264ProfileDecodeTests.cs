// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks that H.264 streams of the High 10, High 4:2:2, High 4:4:4 Predictive and interlaced profiles decode to the same samples as an independent decoder gave.</summary>
public sealed class H264ProfileDecodeTests
{
    /// <summary>
    /// Checks that a stream decodes sample for sample. The streams cover monochrome, 4:2:2 and 4:4:4 video, lossless coding, 10 bits to a sample,
    /// frames and fields coded as macroblock pairs, cropping, several slices, constrained intra prediction, long-term references,
    /// weighted prediction and scaling matrices.
    /// </summary>
    /// <param name="name">The name of the H.264 file and of its list of frame hashes, without the extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("h264-gray-cavlc")]
    [Arguments("h264-gray-cabac")]
    [Arguments("h264-422-cavlc")]
    [Arguments("h264-422-cabac")]
    [Arguments("h264-422-cabac-8x8-weighted")]
    [Arguments("h264-444-cavlc")]
    [Arguments("h264-444-cavlc-8x8")]
    [Arguments("h264-444-cabac")]
    [Arguments("h264-444-cabac-8x8")]
    [Arguments("h264-444-lossless-cavlc")]
    [Arguments("h264-444-lossless-cabac")]
    [Arguments("h264-420-lossless-cabac")]
    [Arguments("h264-10bit-lossless-cabac")]
    [Arguments("h264-10bit-420-cavlc")]
    [Arguments("h264-10bit-420-cabac")]
    [Arguments("h264-10bit-422-cabac")]
    [Arguments("h264-10bit-444-cavlc")]
    [Arguments("h264-10bit-444-cabac")]
    [Arguments("h264-10bit-gray-cabac")]
    [Arguments("h264-mbaff-cabac")]
    [Arguments("h264-mbaff-cavlc")]
    [Arguments("h264-mbaff-cabac-bff")]
    [Arguments("h264-mbaff-cabac-spatial-weighted")]
    [Arguments("h264-mbaff-cavlc-temporal")]
    [Arguments("h264-mbaff-constrained-intra")]
    [Arguments("h264-mbaff-slices")]
    [Arguments("h264-mbaff-422-cabac")]
    [Arguments("h264-mbaff-444-cabac")]
    [Arguments("h264-mbaff-10bit-cabac")]
    [Arguments("h264-fake-interlaced")]
    [Arguments("h264-fake-interlaced-cavlc")]
    [Arguments("h264-crop-odd")]
    [Arguments("h264-crop-422")]
    [Arguments("h264-crop-444")]
    [Arguments("h264-crop-mbaff")]
    [Arguments("h264-slices-cavlc")]
    [Arguments("h264-slices-cabac")]
    [Arguments("h264-constrained-intra")]
    [Arguments("h264-longterm-weighted")]
    [Arguments("h264-scaling-matrix")]
    [Arguments("h264-scaling-matrix-444")]
    [Arguments("h264-scaling-matrix-422-10")]
    [Arguments("h264-field-cabac")]
    [Arguments("h264-field-cavlc")]
    [Arguments("h264-field-cabac-8x8")]
    [Arguments("h264-field-cavlc-8x8")]
    [Arguments("h264-field-cavlc-4x4")]
    [Arguments("h264-field-temporal-bff")]
    [Arguments("h264-field-spatial-multiref")]
    [Arguments("h264-field-444-cabac")]
    [Arguments("h264-field-444-cavlc")]
    [Arguments("h264-field-422-cavlc")]
    [Arguments("h264-field-gray-cabac")]
    [Arguments("h264-field-10bit-cavlc")]
    [Arguments("h264-field-lossless")]
    public Task Stream_MatchesTheReferenceSampleForSample(string name) => VideoFixtures.AssertPicturesMatchAsync(name);
}
