// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Checks that the readers of H.264 sequence and picture parameter sets keep what is valid and refuse what is damaged.</summary>
public sealed class H264ParameterSetReaderTests
{
    /// <summary>The number of reordered frames the video usability tests write.</summary>
    private const int ReorderFrames = 3;

    /// <summary>The highest level of the level table.</summary>
    private const int HighestLevel = 0x34;

    /// <summary>The sequence parameter set number that does not exist.</summary>
    private const int BeyondSequenceParameterSetIdentifier = 32;

    /// <summary>The picture parameter set number that does not exist.</summary>
    private const int BeyondPictureParameterSetIdentifier = 256;

    /// <summary>The frame number bits that are one more than the most allowed.</summary>
    private const int TooManyFrameNumberBits = 17;

    /// <summary>The chroma format that does not exist.</summary>
    private const int BeyondChromaFormat = 4;

    /// <summary>The bit depth that is one more than the most allowed.</summary>
    private const int TooDeep = 15;

    /// <summary>A bit depth the tests write.</summary>
    private const int TenBits = 10;

    /// <summary>The number of macroblocks across that is one more than the most allowed.</summary>
    private const int TooWide = 1_025;

    /// <summary>The cycle length that is one more than the most allowed.</summary>
    private const int TooLongCycle = 256;

    /// <summary>The number of reference pictures that is one more than the most allowed.</summary>
    private const int TooManyReferences = 33;

    /// <summary>The number of bytes kept from a payload to cut it short.</summary>
    private const int CutLength = 3;

    /// <summary>The slice groups that are one more than the most allowed.</summary>
    private const int TooManyGroups = 9;

    /// <summary>The slice group map type that does not exist.</summary>
    private const int BeyondMapType = 7;

    /// <summary>The offset of the base reference frame the cycle tests write.</summary>
    private const int CycleOffset = 2;

    /// <summary>The chroma format of video with three full planes.</summary>
    private const int FullChroma = 3;

    /// <summary>The scaling lists the syntax carries when all three colour planes are full size.</summary>
    private const int AllLists = 12;

    /// <summary>The scaling lists the syntax carries when the colour planes are not all full size.</summary>
    private const int NarrowLists = 8;

    /// <summary>The weight a 4x4 scaling list reaches in the tests that write explicit lists.</summary>
    private const int ListStep = 3;

    /// <summary>The first weight of the default 4x4 list that the tests change.</summary>
    private const int FirstWeight = 8;

    /// <summary>The number of lists the explicit scaling list test sends data for.</summary>
    private const int TwoLists = 2;

    /// <summary>The slice group map type that names the group of every map unit.</summary>
    private const int ExplicitMap = 6;

    /// <summary>The number of bits that carry the group of each map unit when there are three groups.</summary>
    private const int GroupBits = 2;

    /// <summary>The slice group number that is one more than three groups hold.</summary>
    private const int FourthGroup = 3;

    /// <summary>The number of weights in a 4x4 list.</summary>
    private const int SmallListSize = 16;

    /// <summary>Checks that the video usability information of every kind is skipped and that the number of reordered frames is kept.</summary>
    /// <param name="aspect">The aspect ratio indicator, or -1 for none.</param>
    /// <param name="full">Whether the other optional parts are present.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(-1, false)]
    [Arguments(1, true)]
    [Arguments(H264TestVideoUsabilityInformation.ExtendedAspect, true)]
    public async Task SequenceParameterSet_WithVideoUsability_KeepsTheReorderCount(int aspect, bool full)
    {
        var videoUsabilityInformation = new H264TestVideoUsabilityInformation
        {
            AspectRatio = aspect,
            Overscan = full,
            VideoSignal = full,
            ColourDescription = full,
            ChromaLocation = full,
            Timing = full,
            NetworkAbstractionLayerHypotheticalReferenceDecoder = full,
            VideoCodingLayerHypotheticalReferenceDecoder = full,
            ReorderFrames = ReorderFrames,
        };
        var sequenceParameterSet = H264SequenceParameterSetReader.Read(new H264TestSequenceParameterSet { VideoUsabilityInformation = videoUsabilityInformation }.BuildPayload());

        await Assert.That(sequenceParameterSet.MaxNumberReorderFrames).IsEqualTo(ReorderFrames);
    }

    /// <summary>Checks that video usability information with only a network layer decoder, or only a video coding layer decoder, is skipped.</summary>
    /// <param name="networkAbstractionLayer">Whether the network layer parameters are present.</param>
    /// <param name="videoCodingLayer">Whether the video coding layer parameters are present.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, false)]
    [Arguments(false, true)]
    public async Task SequenceParameterSet_WithOneDecoderModel_KeepsTheReorderCount(bool networkAbstractionLayer, bool videoCodingLayer)
    {
        var sequenceParameterSet = H264SequenceParameterSetReader.Read(new H264TestSequenceParameterSet
        {
            VideoUsabilityInformation = new()
            {
                NetworkAbstractionLayerHypotheticalReferenceDecoder = networkAbstractionLayer,
                VideoCodingLayerHypotheticalReferenceDecoder = videoCodingLayer,
                ReorderFrames = ReorderFrames,
            },
        }.BuildPayload());

        await Assert.That(sequenceParameterSet.MaxNumberReorderFrames).IsEqualTo(ReorderFrames);
    }

    /// <summary>Checks that video usability information without a bitstream restriction leaves the reorder count unknown.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SequenceParameterSet_WithoutBitstreamRestriction_LeavesTheReorderCountUnknown()
    {
        var sequenceParameterSet = H264SequenceParameterSetReader.Read(new H264TestSequenceParameterSet { VideoUsabilityInformation = new() }.BuildPayload());

        await Assert.That(sequenceParameterSet.MaxNumberReorderFrames).IsEqualTo(-1);
    }

    /// <summary>Checks that a bitstream restriction cut short, or a decoder model that claims more schedules than there is data for, makes the set damaged.</summary>
    /// <param name="hugeSchedules">Whether the cut comes from a schedule count that is far too big, rather than from missing numbers.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SequenceParameterSet_WithCutShortVideoUsability_Throws(bool hugeSchedules)
    {
        var videoUsabilityInformation = new H264TestVideoUsabilityInformation
        { ReorderFrames = ReorderFrames, CutShort = !hugeSchedules, NetworkAbstractionLayerHypotheticalReferenceDecoder = hugeSchedules, HugeScheduleCount = hugeSchedules };
        var payload = new H264TestSequenceParameterSet { VideoUsabilityInformation = videoUsabilityInformation }.BuildPayload();

        await Assert.That(() => H264SequenceParameterSetReader.Read(payload)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a High 4:4:4 set with separate planes, a deeper sample and lossless coding is read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SequenceParameterSet_High444WithSeparatePlanes_KeepsTheColourFormat()
    {
        var test = new H264TestSequenceParameterSet
        {
            ProfileIndicator = H264TestSequenceParameterSet.HighPredictiveProfile,
            ChromaFormat = FullChroma,
            SeparatePlanes = true,
            BitDepthLuma = TenBits,
            BitDepthChroma = TenBits,
            Bypass = true,
            ScalingMatrix = static bits => WriteLists(bits, AllLists, false),
        };
        var sequenceParameterSet = H264SequenceParameterSetReader.Read(test.BuildPayload());

        await Assert.That(sequenceParameterSet.SeparateColourPlanes).IsTrue();
        await Assert.That(sequenceParameterSet.BitDepthLuma).IsEqualTo(TenBits);
        await Assert.That(sequenceParameterSet.TransformBypass).IsTrue();
        await Assert.That(sequenceParameterSet.ChromaArrayType).IsEqualTo(0);
    }

    /// <summary>Checks that a set with a picture order count cycle keeps the offsets.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SequenceParameterSet_WithOrderCycle_KeepsTheOffsets()
    {
        var sequenceParameterSet = H264SequenceParameterSetReader.Read(new H264TestSequenceParameterSet { OrderType = 1, OffsetsForReferenceFrames = { CycleOffset, CycleOffset } }.BuildPayload());

        await Assert.That(sequenceParameterSet.PictureOrderCount.OffsetForReferenceFrame.Length).IsEqualTo(CycleOffset);
    }

    /// <summary>Checks that a set that is damaged in any one way is refused.</summary>
    /// <param name="kind">Which part is damaged.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("Id")]
    [Arguments("FrameNumBits")]
    [Arguments("ChromaFormat")]
    [Arguments("BitDepthLuma")]
    [Arguments("BitDepthChroma")]
    [Arguments("Width")]
    [Arguments("Cycle")]
    [Arguments("Crop")]
    [Arguments("CropNegative")]
    [Arguments("Cut")]
    public async Task SequenceParameterSet_Damaged_Throws(string kind)
    {
        var payload = DamagedSequenceParameterSet(kind).BuildPayload();

        await Assert.That(() => H264SequenceParameterSetReader.Read(kind == "Cut" ? payload[..CutLength] : payload)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a picture parameter set that is damaged in any one way is refused.</summary>
    /// <param name="kind">Which part is damaged.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("Id")]
    [Arguments("SpsId")]
    [Arguments("List0")]
    [Arguments("List1")]
    [Arguments("Cut")]
    public async Task PictureParameterSet_Damaged_Throws(string kind)
    {
        var sequenceParameterSet = H264SequenceParameterSetReader.Read(new H264TestSequenceParameterSet().BuildPayload());
        var test = new H264TestPictureParameterSet();
        var payload = Array.Empty<byte>();
        switch (kind)
        {
            case "Id":
                {
                    test.Identifier = BeyondPictureParameterSetIdentifier;
                    break;
                }

            case "SpsId":
                {
                    test.SequenceParameterSetIdentifier = BeyondSequenceParameterSetIdentifier;
                    break;
                }

            case "List0":
                {
                    test.DefaultReferenceCount = TooManyReferences;
                    break;
                }

            case "List1":
                {
                    test.DefaultReferenceCountList1 = TooManyReferences;
                    break;
                }

            default:
                {
                    payload = test.BuildPayload()[..1];
                    break;
                }
        }

        await Assert.That(() => H264PictureParameterSetReader.Read(payload.Length > 0 ? payload : test.BuildPayload(), sequenceParameterSet)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a picture parameter set of the High profile keeps its 8x8 transform flag, its scaling lists and its second chroma offset.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PictureParameterSet_WithExtension_KeepsTheHighProfileFields()
    {
        var sequenceParameterSet = H264SequenceParameterSetReader.Read(new H264TestSequenceParameterSet { ProfileIndicator = H264TestSequenceParameterSet.HighProfile }.BuildPayload());
        var pictureParameterSet = H264PictureParameterSetReader.Read(new H264TestPictureParameterSet { Extension = WriteExtension }.BuildPayload(), sequenceParameterSet);

        await Assert.That(pictureParameterSet.Transform8x8).IsTrue();
        await Assert.That(pictureParameterSet.SecondChromaQuantiserOffset).IsEqualTo(1);
    }

    /// <summary>Checks that the parameter sets keep what was sent, ignore what is repeated, and give nothing for numbers that were not sent.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ParameterSets_KeepTheSetsThatWereSent()
    {
        var sets = new H264ParameterSets();
        var sequenceParameterSet = new H264TestSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet();
        await Assert.That(sets.FirstSequenceParameterSet()).IsNull();
        await Assert.That(sets.GetSequenceParameterSet(BeyondSequenceParameterSetIdentifier)).IsNull();
        await Assert.That(sets.GetPictureParameterSet(BeyondPictureParameterSetIdentifier)).IsNull();
        await Assert.That(sets.GetPictureParameterSet(0)).IsNull();

        sets.AddPictureParameterSet(pictureParameterSet.BuildPayload());
        await Assert.That(sets.GetPictureParameterSet(0)).IsNull();

        sets.AddSequenceParameterSet(sequenceParameterSet.BuildPayload());
        sets.AddSequenceParameterSet(sequenceParameterSet.BuildPayload());
        sets.AddPictureParameterSet(pictureParameterSet.BuildPayload());
        await Assert.That(sets.FirstSequenceParameterSet()).IsNotNull();
        await Assert.That(sets.GetPictureParameterSet(0)).IsNotNull();

        sequenceParameterSet.WidthMacroblocks = CycleOffset + 1;
        sets.AddSequenceParameterSet(sequenceParameterSet.BuildPayload());
        await Assert.That(sets.GetPictureParameterSet(0)?.SequenceParameterSetIdentifier).IsEqualTo(0);
        await Assert.That(sets.GetSequenceParameterSet(0)?.WidthInMacroblocks).IsEqualTo(CycleOffset + 1);
    }

    /// <summary>Checks that a picture parameter set number that does not exist is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ParameterSets_PictureParameterSetWithABadNumber_Throws()
    {
        var sets = new H264ParameterSets();
        var payload = new H264TestPictureParameterSet { Identifier = BeyondPictureParameterSetIdentifier }.BuildPayload();

        await Assert.That(() => sets.AddPictureParameterSet(payload)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that explicit scaling lists are read, that a list that begins with a change to 0 is the default and that a zero in the middle repeats the last weight.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ScalingLists_ExplicitLists_AreRead()
    {
        var bits = new H264BitWriter();
        bits.WriteFlag(true);
        bits.WriteSignedExponentialGolomb(-FirstWeight);
        bits.WriteFlag(true);
        bits.WriteSignedExponentialGolomb(ListStep);
        bits.WriteSignedExponentialGolomb(ListStep);
        bits.WriteSignedExponentialGolomb(-(ListStep + ListStep + FirstWeight));
        for (var index = 0; index < NarrowLists - TwoLists; index++)
        {
            bits.WriteFlag(false);
        }

        var data = bits.FinishWithStopBit();
        var reader = new MostSignificantBitReader(data);
        var lists = H264ScalingLists.Read(ref reader, NarrowLists, null);

        await Assert.That(lists.Lists4x4[0].AsSpan().SequenceEqual(lists.Lists4x4[1])).IsFalse();
        await Assert.That(lists.Lists4x4[1][0]).IsEqualTo((byte)(FirstWeight + ListStep));
        await Assert.That(lists.Lists4x4[1][1]).IsEqualTo((byte)(FirstWeight + ListStep + ListStep));
        await Assert.That(lists.Lists4x4[1][SmallListSize - 1]).IsEqualTo((byte)(FirstWeight + ListStep + ListStep));
        await Assert.That(lists.Lists4x4[2].AsSpan().SequenceEqual(lists.Lists4x4[1])).IsTrue();
    }

    /// <summary>Checks that a set with 4:2:0 video and scaling lists reads the eight lists of that chroma format.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SequenceParameterSet_High420WithScalingLists_ReadsTheEightLists()
    {
        var test = new H264TestSequenceParameterSet { ProfileIndicator = H264TestSequenceParameterSet.HighProfile, ScalingMatrix = static bits => WriteLists(bits, NarrowLists, false) };
        var sequenceParameterSet = H264SequenceParameterSetReader.Read(test.BuildPayload());

        await Assert.That(sequenceParameterSet.ChromaFormat).IsEqualTo(1);
        await Assert.That(sequenceParameterSet.SequenceScaling).IsNotNull();
    }

    /// <summary>Checks that a level above the highest in the table gets the room of the highest level.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SequenceParameterSet_WithALevelAboveTheTable_UsesTheHighestLevel()
    {
        var sequenceParameterSet = H264SequenceParameterSetReader.Read(new H264TestSequenceParameterSet().BuildPayload());
        var highest = sequenceParameterSet with { LevelIndicator = HighestLevel };
        var beyond = sequenceParameterSet with { LevelIndicator = byte.MaxValue };
        await Assert.That(beyond.DecodedPictureBufferFrames).IsEqualTo(highest.DecodedPictureBufferFrames);
    }

    /// <summary>Checks that lists that are not sent copy the lists of the sequence when there are some.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ScalingLists_NothingSent_CopiesTheSequenceLists()
    {
        var sequence = H264ScalingLists.FlatLists;
        var data = new byte[] { 0 };
        var reader = new MostSignificantBitReader(data);
        var lists = H264ScalingLists.Read(ref reader, H264ScalingLists.Count4x4, sequence);

        await Assert.That(lists.Lists4x4[0].AsSpan().SequenceEqual(sequence.Lists4x4[0])).IsTrue();
        await Assert.That(lists.Lists8x8[0].AsSpan().SequenceEqual(sequence.Lists8x8[0])).IsTrue();
    }

    /// <summary>Checks that slice groups that are damaged in any one way are refused.</summary>
    /// <param name="kind">Which part is damaged.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("TooManyGroups")]
    [Arguments("BeyondMapType")]
    [Arguments("ExplicitTooLarge")]
    [Arguments("ExplicitNegative")]
    [Arguments("ExplicitBeyondGroup")]
    [Arguments("ExplicitCut")]
    public async Task SliceGroups_Damaged_Throws(string kind)
    {
        var bits = new H264BitWriter();
        var countMinusOne = 2;
        switch (kind)
        {
            case "TooManyGroups":
                {
                    countMinusOne = TooManyGroups;
                    break;
                }

            case "BeyondMapType":
                {
                    bits.WriteUnsignedExponentialGolomb(BeyondMapType);
                    break;
                }

            case "ExplicitTooLarge":
                {
                    bits.WriteUnsignedExponentialGolomb(ExplicitMap);
                    bits.WriteUnsignedExponentialGolomb(TooLongCycle * TooLongCycle * TooLongCycle);
                    break;
                }

            case "ExplicitNegative":
                {
                    bits.WriteUnsignedExponentialGolomb(int.MaxValue);
                    break;
                }

            case "ExplicitBeyondGroup":
                {
                    bits.WriteUnsignedExponentialGolomb(ExplicitMap);
                    bits.WriteUnsignedExponentialGolomb(0);
                    bits.WriteBits(FourthGroup, GroupBits);
                    break;
                }

            default:
                {
                    bits.WriteUnsignedExponentialGolomb(ExplicitMap);
                    bits.WriteUnsignedExponentialGolomb(CycleOffset + CycleOffset);
                    break;
                }
        }

        var data = bits.FinishWithStopBit();
        await Assert.That(() => ReadSliceGroups(data, countMinusOne)).Throws<InvalidDataException>();
    }

    /// <summary>Makes a sequence parameter set that is damaged in one way.</summary>
    /// <param name="kind">Which part is damaged.</param>
    /// <returns>The settings.</returns>
    private static H264TestSequenceParameterSet DamagedSequenceParameterSet(string kind)
    {
        var normal = new H264TestSequenceParameterSet();
        return kind switch
        {
            "Id" => new() { Identifier = BeyondSequenceParameterSetIdentifier },
            "FrameNumBits" => new() { FrameNumberBits = TooManyFrameNumberBits },
            "ChromaFormat" => new() { ProfileIndicator = H264TestSequenceParameterSet.HighProfile, ChromaFormat = BeyondChromaFormat },
            "BitDepthLuma" => new() { ProfileIndicator = H264TestSequenceParameterSet.HighProfile, BitDepthLuma = TooDeep },
            "BitDepthChroma" => new() { ProfileIndicator = H264TestSequenceParameterSet.HighProfile, BitDepthChroma = TooDeep },
            "Width" => new() { WidthMacroblocks = TooWide },
            "Cycle" => new() { OrderType = 1, CycleCountOverride = TooLongCycle },
            "Crop" => new() { CropBottom = normal.HeightMapUnits * TooLongCycle },
            "CropNegative" => new() { CropLeft = normal.WidthMacroblocks * TooLongCycle },
            _ => normal,
        };
    }

    /// <summary>Writes the extension of a picture parameter set: the 8x8 transform flag, narrow scaling lists and a second chroma offset.</summary>
    /// <param name="bits">The writer.</param>
    private static void WriteExtension(H264BitWriter bits)
    {
        bits.WriteFlag(true);
        bits.WriteFlag(true);
        WriteLists(bits, NarrowLists, false);
        bits.WriteSignedExponentialGolomb(1);
    }

    /// <summary>Reads slice groups from a block of bytes.</summary>
    /// <param name="data">The bytes.</param>
    /// <param name="countMinusOne">The number of slice groups minus 1.</param>
    private static void ReadSliceGroups(byte[] data, int countMinusOne)
    {
        var reader = new MostSignificantBitReader(data);
        _ = H264SliceGroupReader.Read(ref reader, countMinusOne);
    }

    /// <summary>Writes the scaling lists of a set: every list sent, each with a weight that rises by the same step to the end of the list.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="count">The number of lists the syntax carries.</param>
    /// <param name="onlyFourByFour">Whether to send only the 4x4 lists, as the picture parameter set does without the 8x8 transform.</param>
    private static void WriteLists(H264BitWriter bits, int count, bool onlyFourByFour)
    {
        for (var index = 0; index < count; index++)
        {
            var send = !onlyFourByFour || index < H264ScalingLists.Count4x4;
            bits.WriteFlag(send);
            if (!send)
            {
                continue;
            }

            var size = index < H264ScalingLists.Count4x4 ? H264ScalingLists.Size4x4 : H264ScalingLists.Size8x8;
            for (var weight = 0; weight < size; weight++)
            {
                bits.WriteSignedExponentialGolomb(weight == 0 ? 1 : 0);
            }
        }
    }
}
