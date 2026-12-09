// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks bidirectional prediction between pictures of every structure: frames, macroblock pair frames and field pairs.</summary>
public sealed partial class H264FullDecoderTests
{
    /// <summary>The frame number of the bidirectional picture, which is decoded third.</summary>
    private const int ThirdPicture = 2;

    /// <summary>The flat value of the first reference picture.</summary>
    private const int EarlyValue = 100;

    /// <summary>The flat value of the second reference picture.</summary>
    private const int LateValue = 200;

    /// <summary>The average of the two flat values, which a bidirectional prediction between them gives.</summary>
    private const int MiddleValue = 150;

    /// <summary>The order count of the first reference picture.</summary>
    private const int EarlyOrder = 0;

    /// <summary>The order count of the second reference picture, which is two frames on.</summary>
    private const int LateStructureOrder = 16;

    /// <summary>The order count of the bidirectional picture.</summary>
    private const int MiddleStructureOrder = 8;

    /// <summary>Checks that a B picture of any structure between two reference pictures of any structure predicts the average of them.</summary>
    /// <param name="macroblockAdaptiveFrameField">Whether frames are coded as macroblock pairs.</param>
    /// <param name="referencesAreFields">Whether the reference pictures are field pairs.</param>
    /// <param name="bidirectionalIsFields">Whether the B picture is a field pair.</param>
    /// <param name="spatial">Whether skipped macroblocks use spatial direct prediction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, false, false, true)]
    [Arguments(false, false, false, false)]
    [Arguments(false, false, true, true)]
    [Arguments(false, false, true, false)]
    [Arguments(false, true, false, true)]
    [Arguments(false, true, false, false)]
    [Arguments(false, true, true, true)]
    [Arguments(false, true, true, false)]
    [Arguments(true, false, false, true)]
    [Arguments(true, false, false, false)]
    [Arguments(true, false, true, true)]
    [Arguments(true, false, true, false)]
    [Arguments(true, true, false, true)]
    [Arguments(true, true, false, false)]
    [Arguments(true, true, true, true)]
    [Arguments(true, true, true, false)]
    public async Task BidirectionalPicture_OfAnyStructure_AveragesTheReferences(bool macroblockAdaptiveFrameField, bool referencesAreFields, bool bidirectionalIsFields, bool spatial)
    {
        var sequenceParameterSet = new H264TestSequenceParameterSet { FrameMacroblocksOnly = false, MacroblockAdaptiveFrameField = macroblockAdaptiveFrameField };
        var pictureParameterSet = new H264TestPictureParameterSet();
        var early = StructuredPicture(sequenceParameterSet, pictureParameterSet, new(referencesAreFields, H264TestSlice.IntraType, EarlyOrder, 0, EarlyValue, true));
        var late = StructuredPicture(sequenceParameterSet, pictureParameterSet, new(referencesAreFields, H264TestSlice.PredictedType, LateStructureOrder, 1, LateValue, false));
        var between = StructuredPicture(sequenceParameterSet, pictureParameterSet, new(bidirectionalIsFields, H264TestSlice.BidirectionalType, MiddleStructureOrder, ThirdPicture, 0, false)
        { Spatial = spatial });
        byte[][][] packets = [.. early.Concat(late).Concat(between).Select(static unit => new[] { unit })];
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, packets);

        await Assert.That(frames).Count().IsEqualTo(AfterTwoFrames + 1);
        await Assert.That(frames[0].Y.AsSpan().ToArray().All(static sample => sample == EarlyValue)).IsTrue();
        await Assert.That(frames[1].Y.AsSpan().ToArray().All(static sample => sample == MiddleValue)).IsTrue();
        await Assert.That(frames[1].U.AsSpan().ToArray().All(static sample => sample == MiddleValue)).IsTrue();
        await Assert.That(frames[AfterTwoFrames].Y.AsSpan().ToArray().All(static sample => sample == LateValue)).IsTrue();
    }

    /// <summary>Makes the NAL units of the slices of a picture in a given structure.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="picture">What the picture is.</param>
    /// <returns>The NAL units, one slice after another.</returns>
    private static byte[][] StructuredPicture(H264TestSequenceParameterSet sequenceParameterSet, H264TestPictureParameterSet pictureParameterSet, StructuredPictureKind picture)
    {
        if (!picture.Fields)
        {
            return new H264TestSlice
            {
                Type = picture.Type,
                IsInstantaneousDecodingRefresh = picture.InstantaneousDecodingRefresh,
                FrameNumber = picture.FrameNumber,
                OrderLeastSignificantBits = picture.Order,
                ReferenceIndicator = picture.Type == H264TestSlice.BidirectionalType ? 0 : 1,
                DirectSpatial = picture.Spatial,
                FieldPairs = [true, false, false, true],
                Macroblocks = StructuredMacroblocks(picture, sequenceParameterSet.FrameMacroblocks),
            }.Build(sequenceParameterSet, pictureParameterSet)[0..1];
        }

        var fieldMacroblocks = sequenceParameterSet.FrameMacroblocks / PairSize;
        var units = new List<byte[]>();
        for (var parity = 0; parity < PairSize; parity++)
        {
            var type = picture.InstantaneousDecodingRefresh && parity == 1 ? H264TestSlice.IntraType : picture.Type;
            units.AddRange(new H264TestSlice
            {
                Type = type,
                IsInstantaneousDecodingRefresh = picture.InstantaneousDecodingRefresh && parity == 0,
                FieldPicture = true,
                BottomField = parity == 1,
                FrameNumber = picture.FrameNumber,
                OrderLeastSignificantBits = picture.Order + parity,
                ReferenceIndicator = picture.Type == H264TestSlice.BidirectionalType ? 0 : 1,
                DirectSpatial = picture.Spatial,
                Macroblocks = StructuredMacroblocks(picture with { Type = type }, fieldMacroblocks),
            }.Build(sequenceParameterSet, pictureParameterSet));
        }

        return [.. units];
    }

    /// <summary>Makes the macroblocks of a slice of a structured picture: flat for pictures that carry samples and skipped for B pictures.</summary>
    /// <param name="picture">What the picture is.</param>
    /// <param name="count">The macroblocks in the slice.</param>
    /// <returns>The macroblocks.</returns>
    private static int[] StructuredMacroblocks(StructuredPictureKind picture, int count) =>
        picture.Type == H264TestSlice.BidirectionalType ? SkippedSeeds(count) : [.. Enumerable.Repeat(H264TestSlice.FlatBase + picture.Value, count)];

    /// <summary>What a picture of the structure tests is.</summary>
    /// <param name="Fields">Whether it is coded as two fields.</param>
    /// <param name="Type">The slice type.</param>
    /// <param name="Order">The picture order count least significant bits of its first field or of the frame.</param>
    /// <param name="FrameNumber">The frame number.</param>
    /// <param name="Value">The flat sample value of the picture.</param>
    /// <param name="InstantaneousDecodingRefresh">Whether it is an IDR picture.</param>
    private readonly record struct StructuredPictureKind(bool Fields, int Type, int Order, int FrameNumber, int Value, bool InstantaneousDecodingRefresh)
    {
        /// <summary>Gets a value indicating whether skipped B macroblocks use spatial direct prediction.</summary>
        internal bool Spatial { get; init; } = true;
    }
}
