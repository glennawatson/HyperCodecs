// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.MpegVideo;

namespace HyperCodecs.Tests;

/// <summary>Tests how long a picture of an elementary stream is shown for, and the sampling that a sequence has.</summary>
public sealed class MpegVideoFilePictureTests
{
    /// <summary>The frames a second.</summary>
    private const int Rate = 25;

    /// <summary>The side of the test sequences.</summary>
    private const int Side = 32;

    /// <summary>The allowed difference between two durations.</summary>
    private const double Tolerance = 1e-9;

    /// <summary>The bits of a picture header's tail, which the tests do not use.</summary>
    private const int NoBits = 0;

    /// <summary>The temporal reference of the test pictures.</summary>
    private const int Reference = 0;

    /// <summary>Checks that a frame that repeats its first field is shown for longer, by the amount the scan type and field order say.</summary>
    /// <param name="progressive">Whether the sequence is progressive.</param>
    /// <param name="topFieldFirst">Whether the top field is first.</param>
    /// <param name="frames">How many frame periods the picture lasts.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, true, 1.5)]
    [Arguments(false, false, 1.5)]
    [Arguments(true, true, 3.0)]
    [Arguments(true, false, 2.0)]
    public async Task Duration_RepeatedFirstField_ScalesTheFramePeriod(bool progressive, bool topFieldFirst, double frames)
    {
        var picture = Picture(progressive, new(NoBits, true, false, false, false, topFieldFirst, MpegVideoPictureStructure.Frame, false, true));
        await Assert.That(picture.Duration).IsEqualTo(frames / Rate).Within(Tolerance);
    }

    /// <summary>Checks that a picture that does not repeat a field is shown for one frame period.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Duration_PlainFrame_IsOneFramePeriod() =>
        await Assert.That(Picture(true, MpegVideoPictureCoding.Frame).Duration).IsEqualTo(1D / Rate).Within(Tolerance);

    /// <summary>Checks the horizontal chroma shift of each chroma format.</summary>
    /// <param name="chroma">The chroma format.</param>
    /// <param name="shift">The shift.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ChromaSampling.Yuv420, 1)]
    [Arguments(ChromaSampling.Yuv422, 1)]
    [Arguments(ChromaSampling.Yuv444, 0)]
    public async Task HorizontalShift_ChromaFormat_GivesTheShift(int chroma, int shift) =>
        await Assert.That(Sequence(chroma, true).HorizontalShift).IsEqualTo(shift);

    /// <summary>Makes a picture of a sequence.</summary>
    /// <param name="progressive">Whether the sequence is progressive.</param>
    /// <param name="coding">The coding of the picture.</param>
    /// <returns>The picture.</returns>
    private static MpegVideoFilePicture Picture(bool progressive, MpegVideoPictureCoding coding) =>
        new(0, 0, new(MpegVideoPictureType.Intra, Reference, default, default), coding, Sequence(ChromaSampling.Yuv420, progressive), true);

    /// <summary>Makes a sequence.</summary>
    /// <param name="chroma">The chroma format.</param>
    /// <param name="progressive">Whether the sequence is progressive.</param>
    /// <returns>The sequence.</returns>
    private static MpegVideoSequence Sequence(int chroma, bool progressive) => new(Side, Side, chroma, progressive, true, false, new(default, Rate, 1));
}
