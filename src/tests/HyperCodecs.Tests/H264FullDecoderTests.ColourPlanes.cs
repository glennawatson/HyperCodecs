// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks pictures whose three colour planes are coded as slices of their own.</summary>
public sealed partial class H264FullDecoderTests
{
    /// <summary>The chroma format that has three full size planes.</summary>
    private const int ThreePlanes = 3;

    /// <summary>The number of colour planes.</summary>
    private const int PlaneCount = 3;

    /// <summary>The seed step between the planes of a picture.</summary>
    private const int PlaneStep = 7;

    /// <summary>The seed step between the pictures of a stream.</summary>
    private const int FrameStep = 90;

    /// <summary>Checks that each slice of a picture with separately coded colour planes decodes into the plane it names.</summary>
    /// <param name="partitioned">Whether the slices of the second picture are written as data partitions.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SeparateColourPlanes_EachSliceFillsItsOwnPlane(bool partitioned)
    {
        var sequenceParameterSet = new H264TestSequenceParameterSet { ProfileIndicator = H264TestSequenceParameterSet.HighPredictiveProfile, ChromaFormat = ThreePlanes, SeparatePlanes = true };
        var pictureParameterSet = new H264TestPictureParameterSet();
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            PlanePicture(sequenceParameterSet, pictureParameterSet, 0, false),
            PlanePicture(sequenceParameterSet, pictureParameterSet, 1, partitioned));

        await Assert.That(frames).Count().IsEqualTo(TwoFrames);
        for (var picture = 0; picture < TwoFrames; picture++)
        {
            await Assert.That(PlaneMatches(sequenceParameterSet, picture, 0, frames[picture].Y)).IsTrue();
            await Assert.That(PlaneMatches(sequenceParameterSet, picture, 1, frames[picture].U)).IsTrue();
            await Assert.That(PlaneMatches(sequenceParameterSet, picture, PlaneCount - 1, frames[picture].V)).IsTrue();
        }
    }

    /// <summary>Checks that a lost frame is made up for every colour plane when the planes are coded separately.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SeparateColourPlanes_WithAGapInFrameNumbers_MakesUpEveryPlane()
    {
        var sequenceParameterSet = new H264TestSequenceParameterSet
        {
            ProfileIndicator = H264TestSequenceParameterSet.HighPredictiveProfile,
            ChromaFormat = ThreePlanes,
            SeparatePlanes = true,
            GapsAllowed = true,
            MaxReferenceFrames = TwoFrames,
        };
        var pictureParameterSet = new H264TestPictureParameterSet();
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            PlanePicture(sequenceParameterSet, pictureParameterSet, 0, false),
            PlanePicture(sequenceParameterSet, pictureParameterSet, FourthFrame, false));

        await Assert.That(frames).Count().IsEqualTo(TwoFrames);
    }

    /// <summary>Gets the seed of the first macroblock of a colour plane of a picture.</summary>
    /// <param name="picture">The index of the picture.</param>
    /// <param name="plane">The colour plane.</param>
    /// <returns>The seed.</returns>
    private static int PlaneSeed(int picture, int plane) => FirstSeed + (picture * FrameStep) + (plane * PlaneStep);

    /// <summary>Checks that a decoded plane holds the samples the macroblocks of a colour plane were written with.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="picture">The index of the picture.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="decoded">The decoded plane.</param>
    /// <returns>Whether every sample matches.</returns>
    private static bool PlaneMatches(
        H264TestSequenceParameterSet sequenceParameterSet,
        int picture,
        int plane,
        byte[] decoded) => ImageOf(sequenceParameterSet, PlaneSeed(picture, plane)).Luma.AsSpan().SequenceEqual(decoded);

    /// <summary>Makes the NAL units of a picture with a slice for each colour plane.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="picture">The index of the picture; the first is an IDR picture.</param>
    /// <param name="partitioned">Whether to write the slices as data partitions.</param>
    /// <returns>The NAL units, which make one packet.</returns>
    private static byte[][] PlanePicture(H264TestSequenceParameterSet sequenceParameterSet, H264TestPictureParameterSet pictureParameterSet, int picture, bool partitioned)
    {
        List<byte[]> units = [];
        for (var plane = 0; plane < PlaneCount; plane++)
        {
            var slice = new H264TestSlice
            {
                IsInstantaneousDecodingRefresh = picture == 0,
                FrameNumber = picture,
                OrderLeastSignificantBits = picture * LateOrder,
                ColourPlane = plane,
                Partitioned = partitioned,
                Macroblocks = Seeds(PlaneSeed(picture, plane), sequenceParameterSet.FrameMacroblocks),
            };
            units.AddRange(slice.Build(sequenceParameterSet, pictureParameterSet));
        }

        return [.. units];
    }
}
