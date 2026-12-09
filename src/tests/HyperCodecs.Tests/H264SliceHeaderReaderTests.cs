// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Checks that the reader of H.264 slice headers keeps what is valid and refuses what is damaged.</summary>
public sealed class H264SliceHeaderReaderTests
{
    /// <summary>The NAL unit header byte of a reference slice that is not an IDR slice.</summary>
    private const byte ReferenceSliceHeader = (1 << 5) | H264TestNetworkAbstractionLayer.SliceType;

    /// <summary>The NAL unit header byte of a slice that is not a reference.</summary>
    private const byte PlainSliceHeader = H264TestNetworkAbstractionLayer.SliceType;

    /// <summary>The slice type of B slices.</summary>
    private const int BType = 1;

    /// <summary>The slice type that does not exist.</summary>
    private const int BeyondType = 10;

    /// <summary>The colour plane number that does not exist.</summary>
    private const int BeyondPlane = 3;

    /// <summary>The chroma format of video with three full planes.</summary>
    private const int Chroma444 = 3;

    /// <summary>The bits of colour_plane_id.</summary>
    private const int ColourPlaneBits = 2;

    /// <summary>The number of reference pictures the weight table of a test covers.</summary>
    private const int TwoEntries = 2;

    /// <summary>The number of reference pictures that is one more than the most allowed.</summary>
    private const int TooManyReferences = 33;

    /// <summary>The weight denominator exponent that is one more than the most allowed.</summary>
    private const int TooLargeDenominator = 8;

    /// <summary>The cabac_init_idc that does not exist.</summary>
    private const int BeyondInitialisation = 3;

    /// <summary>The number of commands that is more than a header may hold.</summary>
    private const int TooManyCommands = 70;

    /// <summary>The memory management control operation that does not exist.</summary>
    private const int BeyondOperation = 7;

    /// <summary>The operation that marks every reference picture as unused.</summary>
    private const int ClearOperation = 5;

    /// <summary>The list modification idc that does not exist.</summary>
    private const int BeyondModification = 4;

    /// <summary>The idc that ends the list modification commands.</summary>
    private const int EndModification = 3;

    /// <summary>The bits of the picture order count of the test streams.</summary>
    private const int OrderBits = 8;

    /// <summary>The bits of the frame number of the test streams.</summary>
    private const int FrameBits = 4;

    /// <summary>The denominator exponent the valid weight tables use.</summary>
    private const int Denominator = 2;

    /// <summary>The weight the valid weight tables use.</summary>
    private const int Weight = 5;

    /// <summary>Checks that a slice of a type that does not exist is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_UnknownSliceType_Throws()
    {
        var bits = new H264BitWriter();
        bits.WriteUnsignedExponentialGolomb(0);
        bits.WriteUnsignedExponentialGolomb(BeyondType);
        bits.WriteUnsignedExponentialGolomb(0);

        await Assert.That(() => Read(new(), new(), bits, ReferenceSliceHeader)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a colour plane number that does not exist is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_UnknownColourPlane_Throws()
    {
        var sequenceParameterSet = new H264TestSequenceParameterSet { ProfileIndicator = H264TestSequenceParameterSet.HighPredictiveProfile, ChromaFormat = Chroma444, SeparatePlanes = true };
        var bits = new H264BitWriter();
        bits.WriteUnsignedExponentialGolomb(0);
        bits.WriteUnsignedExponentialGolomb(0);
        bits.WriteUnsignedExponentialGolomb(0);
        bits.WriteBits(BeyondPlane, ColourPlaneBits);

        await Assert.That(() => Read(sequenceParameterSet, new(), bits, ReferenceSliceHeader)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a header that stops short is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_CutShortHeader_Throws()
    {
        var bits = new H264BitWriter();
        bits.WriteUnsignedExponentialGolomb(0);
        bits.WriteUnsignedExponentialGolomb(H264TestSlice.IntraType);
        bits.WriteUnsignedExponentialGolomb(0);

        await Assert.That(() => Read(new(), new(), bits, ReferenceSliceHeader)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a slice that names a picture parameter set that was not sent is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_UnknownPictureParameterSet_Throws()
    {
        var bits = new H264BitWriter();
        bits.WriteUnsignedExponentialGolomb(0);
        bits.WriteUnsignedExponentialGolomb(0);
        bits.WriteUnsignedExponentialGolomb(1);

        await Assert.That(() => Read(new(), new(), bits, ReferenceSliceHeader)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a reference list of more pictures than there can be is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_TooManyActiveReferences_Throws()
    {
        var bits = Start(H264TestSlice.PredictedType);
        bits.WriteFlag(true);
        bits.WriteUnsignedExponentialGolomb(TooManyReferences - 1);

        await Assert.That(() => Read(new(), new(), bits, ReferenceSliceHeader)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a reference list command that does not exist is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_UnknownListCommand_Throws()
    {
        var bits = Start(H264TestSlice.PredictedType);
        bits.WriteFlag(false);
        bits.WriteFlag(true);
        bits.WriteUnsignedExponentialGolomb(BeyondModification);

        await Assert.That(() => Read(new(), new(), bits, ReferenceSliceHeader)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that more list commands than a header may hold are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_TooManyListCommands_Throws()
    {
        var bits = Start(H264TestSlice.PredictedType);
        bits.WriteFlag(false);
        bits.WriteFlag(true);
        for (var index = 0; index < TooManyCommands; index++)
        {
            bits.WriteUnsignedExponentialGolomb(0);
            bits.WriteUnsignedExponentialGolomb(0);
        }

        bits.WriteUnsignedExponentialGolomb(EndModification);

        await Assert.That(() => Read(new(), new(), bits, ReferenceSliceHeader)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a weight denominator that is too large is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_TooLargeWeightDenominator_Throws()
    {
        var bits = Start(H264TestSlice.PredictedType);
        bits.WriteFlag(false);
        bits.WriteFlag(false);
        bits.WriteUnsignedExponentialGolomb(TooLargeDenominator);
        bits.WriteUnsignedExponentialGolomb(0);

        await Assert.That(() => Read(new(), new() { WeightedPrediction = true }, bits, ReferenceSliceHeader)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a memory management control operation that does not exist is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_UnknownMarkingOperation_Throws()
    {
        var bits = Start(H264TestSlice.IntraType);
        bits.WriteFlag(true);
        bits.WriteUnsignedExponentialGolomb(BeyondOperation);

        await Assert.That(() => Read(new(), new(), bits, ReferenceSliceHeader)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that more marking operations than a header may hold are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_TooManyMarkingOperations_Throws()
    {
        var bits = Start(H264TestSlice.IntraType);
        bits.WriteFlag(true);
        for (var index = 0; index < TooManyCommands; index++)
        {
            bits.WriteUnsignedExponentialGolomb(ClearOperation);
        }

        await Assert.That(() => Read(new(), new(), bits, ReferenceSliceHeader)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a CABAC initialisation number that does not exist is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_UnknownContextAdaptiveBinaryArithmeticCodingInitialisation_Throws()
    {
        var bits = Start(H264TestSlice.PredictedType);
        bits.WriteFlag(false);
        bits.WriteFlag(false);
        bits.WriteFlag(false);
        bits.WriteUnsignedExponentialGolomb(BeyondInitialisation);

        await Assert.That(() => Read(new(), new() { ContextAdaptiveBinaryArithmeticCoding = true }, bits, ReferenceSliceHeader)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that an explicit weight table of a P slice is read and that the header after it is found.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_PredictedSliceWithWeights_ReadsTheTable()
    {
        var bits = Start(H264TestSlice.PredictedType);
        bits.WriteFlag(false);
        bits.WriteFlag(false);
        WriteWeights(bits, 1);
        bits.WriteFlag(false);
        bits.WriteSignedExponentialGolomb(0);
        bits.WriteUnsignedExponentialGolomb(1);

        var header = Read(new(), new() { WeightedPrediction = true }, bits, ReferenceSliceHeader);

        await Assert.That(header.References.HasWeights).IsTrue();
        await Assert.That(header.References.WeightStorage.List0.Count).IsEqualTo(1);
        await Assert.That(header.References.WeightStorage.List0[0].LumaWeight).IsEqualTo(Weight);
    }

    /// <summary>Checks that an explicit weight table of a B slice carries both lists.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_BidirectionalSliceWithWeights_ReadsBothLists()
    {
        var bits = Start(BType);
        bits.WriteFlag(true);
        bits.WriteFlag(false);
        bits.WriteFlag(false);
        bits.WriteFlag(false);
        WriteWeights(bits, TwoEntries);
        bits.WriteFlag(false);
        bits.WriteSignedExponentialGolomb(0);
        bits.WriteUnsignedExponentialGolomb(1);

        var header = Read(new(), new() { WeightedBidirectionalPredictionIndicator = 1 }, bits, ReferenceSliceHeader);

        await Assert.That(header.References.WeightStorage.List0.Count).IsEqualTo(1);
        await Assert.That(header.References.WeightStorage.List1.Count).IsEqualTo(1);
    }

    /// <summary>Checks that a slice that is not a reference has no marking.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_NonReferenceSlice_HasNoMarking()
    {
        var bits = Start(H264TestSlice.IntraType);
        bits.WriteSignedExponentialGolomb(0);
        bits.WriteUnsignedExponentialGolomb(1);

        var header = Read(new(), new(), bits, PlainSliceHeader);

        await Assert.That(header.Marking.Adaptive).IsFalse();
        await Assert.That(header.NetworkAbstractionLayerReferenceIndicator).IsEqualTo(0);
    }

    /// <summary>Checks that a slice whose picture parameter set names a sequence parameter set that was not sent is refused as an unknown picture parameter set.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_PictureParameterSetOfAMissingSequenceSet_Throws()
    {
        var bits = new H264BitWriter();
        bits.WriteUnsignedExponentialGolomb(0);
        bits.WriteUnsignedExponentialGolomb(0);
        bits.WriteUnsignedExponentialGolomb(0);

        await Assert.That(() => Read(new(), new() { SequenceParameterSetIdentifier = 1 }, bits, ReferenceSliceHeader)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a slice of a picture parameter set without deblocking control leaves the filter on.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_WithoutDeblockingControl_LeavesTheFilterOn()
    {
        var bits = Start(H264TestSlice.IntraType);
        bits.WriteSignedExponentialGolomb(0);

        var header = Read(new(), new() { DeblockingControlPresent = false }, bits, PlainSliceHeader);

        await Assert.That(header.Tail.DisableDeblockingFilterIndicator).IsEqualTo(0);
    }

    /// <summary>Reads a header written into a writer, with the parameter sets of the test streams.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="bits">The header.</param>
    /// <param name="networkAbstractionLayerHeader">The NAL unit header byte.</param>
    /// <returns>The header that was read.</returns>
    private static H264SliceHeader Read(H264TestSequenceParameterSet sequenceParameterSet, H264TestPictureParameterSet pictureParameterSet, H264BitWriter bits, byte networkAbstractionLayerHeader)
    {
        var sets = new H264ParameterSets();
        sets.AddSequenceParameterSet(sequenceParameterSet.BuildPayload());
        sets.AddPictureParameterSet(pictureParameterSet.BuildPayload());
        var header = new H264SliceHeader();
        H264SliceHeaderReader.Read(bits.FinishWithStopBit(), networkAbstractionLayerHeader, sets, header, out _, out _, out _);
        return header;
    }

    /// <summary>Starts the header of a slice that is not an IDR slice, up to the picture order count.</summary>
    /// <param name="sliceType">The slice type.</param>
    /// <returns>The writer.</returns>
    private static H264BitWriter Start(int sliceType)
    {
        var bits = new H264BitWriter();
        bits.WriteUnsignedExponentialGolomb(0);
        bits.WriteUnsignedExponentialGolomb((uint)sliceType);
        bits.WriteUnsignedExponentialGolomb(0);
        bits.WriteBits(1, FrameBits);
        bits.WriteBits(0, OrderBits);
        return bits;
    }

    /// <summary>Writes a table of explicit weights with one entry in each list it has.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="lists">The number of lists: 1 for a P slice, 2 for a B slice.</param>
    private static void WriteWeights(H264BitWriter bits, int lists)
    {
        bits.WriteUnsignedExponentialGolomb(Denominator);
        bits.WriteUnsignedExponentialGolomb(Denominator);
        for (var list = 0; list < lists; list++)
        {
            bits.WriteFlag(true);
            bits.WriteSignedExponentialGolomb(Weight);
            bits.WriteSignedExponentialGolomb(0);
            bits.WriteFlag(true);
            bits.WriteSignedExponentialGolomb(Weight);
            bits.WriteSignedExponentialGolomb(0);
            bits.WriteSignedExponentialGolomb(Weight);
            bits.WriteSignedExponentialGolomb(0);
        }
    }
}
