// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks that slice data that is not a valid stream is refused with the check that fits the first thing wrong with it, in both engines and both entropy coders.</summary>
public sealed class H264GarbageSliceTests
{
    /// <summary>The number of pictures that come before the slice with garbage, so that it has pictures to refer to.</summary>
    private const int ReferencePictures = 4;

    /// <summary>The picture order count step between the pictures.</summary>
    private const int OrderStep = 4;

    /// <summary>The seed of the first macroblock of the first reference picture.</summary>
    private const int FirstSeed = 10;

    /// <summary>The frame number of the picture with the garbage.</summary>
    private const int GarbageFrame = ReferencePictures;

    /// <summary>The picture order count least significant bits of the picture with the garbage.</summary>
    private const int GarbageOrder = ReferencePictures * OrderStep;

    /// <summary>The number of colour planes of 4:4:4 video coded as separate planes.</summary>
    private const int PlaneCount = 3;

    /// <summary>The number of different macroblocks a slice of garbage may start at.</summary>
    private const int FirstMacroblocks = 3;

    /// <summary>The number of disable_deblocking_filter_idc values.</summary>
    private const int DeblockingModes = 3;

    /// <summary>The most reference frames the sequence allows.</summary>
    private const int MaximumReferences = 16;

    /// <summary>Checks that the slice data is refused with the message of the check it trips first.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <param name="sliceType">The slice type: 0 for P, 1 for B, 2 for I and 4 for SI.</param>
    /// <param name="arithmeticCoding">Whether the slice data is arithmetic coded.</param>
    /// <param name="seed">The seed of the garbage.</param>
    /// <param name="message">The message of the exception.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, 1, true, 5633, "An H.264 coefficient level is too large.")]
    [Arguments(true, 2, true, 5641, "An H.264 quantiser change is not valid.")]
    [Arguments(true, 0, true, 355, "An H.264 slice is cut short.")]
    [Arguments(true, 4, true, 0, "An H.264 slice is cut short.")]
    public async Task Decode_Garbage_IsRefusedByTheCheckItTrips(bool interlaced, int sliceType, bool arithmeticCoding, int seed, string message)
    {
        var exception = await Assert.That(() => Decode(new(interlaced, false, true, false, 0), sliceType, arithmeticCoding, seed)).Throws<InvalidDataException>();
        await Assert.That(exception?.Message).IsEqualTo(message);
    }

    /// <summary>Decodes reference pictures and then a slice of garbage.</summary>
    /// <param name="shape">The kind of stream.</param>
    /// <param name="sliceType">The slice type.</param>
    /// <param name="arithmeticCoding">Whether the slice data is arithmetic coded.</param>
    /// <param name="seed">The seed of the garbage.</param>
    /// <param name="data">The slice data to decode instead of garbage, or <see langword="null"/>.</param>
    internal static void Decode(H264GarbageShape shape, int sliceType, bool arithmeticCoding, int seed, byte[]? data = null)
    {
        var sequenceParameterSet = shape.MakeSequence(sliceType == H264TestSlice.SwitchingIntraType || shape.Partitioned, MaximumReferences);
        var plain = new H264TestPictureParameterSet();
        var coded = shape.MakePicture(arithmeticCoding);
        var packets = new List<byte[][]>();
        for (var frame = 0; frame < ReferencePictures; frame++)
        {
            packets.Add(ReferencePacket(shape, sequenceParameterSet, plain, frame));
        }

        var isInter = sliceType is H264TestSlice.PredictedType or H264TestSlice.BidirectionalType;
        var slice = new H264TestSlice
        {
            Type = sliceType,
            FrameNumber = GarbageFrame,
            OrderLeastSignificantBits = GarbageOrder,
            ActiveReferences = isInter ? ReferencePictures : 0,
            ActiveReferencesList1 = sliceType == H264TestSlice.BidirectionalType ? ReferencePictures : 0,
            DirectSpatial = shape.Spatial,
            Weights = shape.MakeWeights(ReferencePictures),
            Partitioned = shape.Partitioned,
            ColourPlane = shape.Format == H264GarbageShape.SeparatePlanes ? seed % PlaneCount : 0,
            DisableDeblocking = seed % DeblockingModes,
            FirstMacroblock = (seed / DeblockingModes) % FirstMacroblocks,
            RawSliceData = data ?? H264GarbageSliceData.Make(seed),
        }.Build(sequenceParameterSet, coded);
        packets.Add([coded.Build(), .. slice]);
        _ = H264TestDecoder.Decode(sequenceParameterSet, plain, [.. packets]);
    }

    /// <summary>Makes the NAL units of one reference picture: a slice for each colour plane.</summary>
    /// <param name="shape">The kind of stream.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="plain">The picture parameter set of the reference pictures.</param>
    /// <param name="frame">The frame number.</param>
    /// <returns>The NAL units.</returns>
    private static byte[][] ReferencePacket(H264GarbageShape shape, H264TestSequenceParameterSet sequenceParameterSet, H264TestPictureParameterSet plain, int frame)
    {
        var planes = shape.Format == H264GarbageShape.SeparatePlanes ? PlaneCount : 1;
        var units = new List<byte[]>();
        for (var plane = 0; plane < planes; plane++)
        {
            units.AddRange(
                new H264TestSlice
                {
                    IsInstantaneousDecodingRefresh = frame == 0,
                    FrameNumber = frame,
                    OrderLeastSignificantBits = frame * OrderStep,
                    ColourPlane = plane,
                    LongTermReference = frame == 0 && (shape.Tools & H264GarbageShape.LongTermReferences) != 0,
                    Marking = shape.MakeMarking(frame),
                    Macroblocks = H264FullDecoderTests.Seeds(FirstSeed + frame, sequenceParameterSet.FrameMacroblocks),
                }.Build(sequenceParameterSet, plain));
        }

        return [.. units];
    }
}
