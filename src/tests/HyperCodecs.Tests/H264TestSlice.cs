// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The settings of a slice the tests write: a header and macroblocks that are I_PCM, skipped, or switching intra.</summary>
internal sealed class H264TestSlice
{
    /// <summary>The macroblock value that stands for a skipped macroblock.</summary>
    internal const int Skipped = -1;

    /// <summary>The macroblock value that stands for an SI macroblock without residual.</summary>
    internal const int SwitchingIntra = -2;

    /// <summary>The macroblock value that stands for a 16x16 macroblock of a P slice that predicts from list 0 with no residual.</summary>
    internal const int PredictedList0 = -3;

    /// <summary>The macroblock value that stands for a 16x16 macroblock of a B slice that predicts from list 0 with no residual.</summary>
    internal const int BidirectionalList0 = -4;

    /// <summary>The macroblock value that stands for a 16x16 macroblock of a B slice that predicts from list 1 with no residual.</summary>
    internal const int BidirectionalList1 = -5;

    /// <summary>The macroblock value that stands for a 16x16 macroblock of a B slice that predicts from both lists with no residual.</summary>
    internal const int BidirectionalBoth = -6;

    /// <summary>The seed from which up, minus this value, is the one value of every sample of a flat macroblock.</summary>
    internal const int FlatBase = 1000;

    /// <summary>The slice type of P slices.</summary>
    internal const int PredictedType = 0;

    /// <summary>The slice type of B slices.</summary>
    internal const int BidirectionalType = 1;

    /// <summary>The slice type of I slices.</summary>
    internal const int IntraType = 2;

    /// <summary>The slice type of SP slices.</summary>
    internal const int SwitchingPredictedType = 3;

    /// <summary>The slice type of SI slices.</summary>
    internal const int SwitchingIntraType = 4;

    /// <summary>The macroblock type of I_PCM in an I slice.</summary>
    private const int PulseCodeModulationType = 25;

    /// <summary>The number of macroblock types before the intra types in a P slice.</summary>
    private const int PredictedIntraOffset = 5;

    /// <summary>The number of macroblock types before the intra types in a B slice.</summary>
    private const int BidirectionalIntraOffset = 23;

    /// <summary>The number of macroblock types before the intra types in an SI slice.</summary>
    private const int SwitchingIntraOffset = 1;

    /// <summary>The code number of the coded block pattern 0 of an intra macroblock with chroma.</summary>
    private const int IntraEmptyPattern = 3;

    /// <summary>The modification_of_pic_nums_idc that ends the list of modifications.</summary>
    private const int EndModification = 3;

    /// <summary>The bits of colour_plane_id.</summary>
    private const int ColourPlaneBits = 2;

    /// <summary>The number of 4x4 blocks of a macroblock.</summary>
    private const int BlockCount = 16;

    /// <summary>The number of chroma planes.</summary>
    private const int ChromaPlanes = 2;

    /// <summary>The width and height of the chroma of a macroblock.</summary>
    private const int ChromaSide = 8;

    /// <summary>The bits of a sample.</summary>
    private const int ByteBits = 8;

    /// <summary>The value that makes the bytes of one raw partition differ from those of the other.</summary>
    private const int RawPartitionXor = 0x5A;

    /// <summary>The distance between the macroblocks of a macroblock pair, as an address difference.</summary>
    private const int PairSize = 2;

    /// <summary>The value the seed is multiplied by to make the sample values.</summary>
    private const int SeedStep = 37;

    /// <summary>The step of the sample values along a row.</summary>
    private const int ColumnStep = 3;

    /// <summary>The step of the sample values down a column.</summary>
    private const int RowStep = 5;

    /// <summary>The number of values a sample takes, which leaves out 0.</summary>
    private const int SampleRange = 254;

    /// <summary>The number of references of list 0 the header says, which tells whether a macroblock writes a reference index.</summary>
    private int _count0;

    /// <summary>The number of references of list 1 the header says.</summary>
    private int _count1;

    /// <summary>Gets or sets the slice type.</summary>
    internal int Type { get; set; } = IntraType;

    /// <summary>Gets or sets the address of the first macroblock, in macroblocks or pairs.</summary>
    internal int FirstMacroblock { get; set; }

    /// <summary>Gets or sets the frame number.</summary>
    internal int FrameNumber { get; set; }

    /// <summary>Gets or sets a value indicating whether the picture is a field.</summary>
    internal bool FieldPicture { get; set; }

    /// <summary>Gets or sets a value indicating whether the field is the bottom field.</summary>
    internal bool BottomField { get; set; }

    /// <summary>Gets or sets a value indicating whether the slice is an IDR slice.</summary>
    internal bool IsInstantaneousDecodingRefresh { get; set; }

    /// <summary>Gets or sets the idr_pic_id.</summary>
    internal int InstantaneousDecodingRefreshPictureIdentifier { get; set; }

    /// <summary>Gets or sets the nal_ref_idc.</summary>
    internal int ReferenceIndicator { get; set; } = 1;

    /// <summary>Gets or sets the pic_order_cnt_lsb.</summary>
    internal int OrderLeastSignificantBits { get; set; }

    /// <summary>Gets or sets the delta_pic_order_cnt_bottom.</summary>
    internal int DeltaOrderBottom { get; set; }

    /// <summary>Gets or sets the first delta_pic_order_cnt.</summary>
    internal int DeltaOrderZero { get; set; }

    /// <summary>Gets or sets the second delta_pic_order_cnt.</summary>
    internal int DeltaOrderOne { get; set; }

    /// <summary>Gets or sets the redundant_pic_cnt.</summary>
    internal int RedundantPictureCount { get; set; }

    /// <summary>Gets or sets the number of references in list 0 the slice uses, or 0 for the default.</summary>
    internal int ActiveReferences { get; set; }

    /// <summary>Gets or sets the number of references in list 1 the B slice uses, or 0 for the default.</summary>
    internal int ActiveReferencesList1 { get; set; }

    /// <summary>Gets or sets the reference list modification commands of list 0.</summary>
    internal H264TestCommand[] Modifications { get; init; } = [];

    /// <summary>Gets or sets the reference list modification commands of list 1.</summary>
    internal H264TestCommand[] ModificationsList1 { get; init; } = [];

    /// <summary>Gets or sets a value indicating whether B slices predict the motion of skipped macroblocks from their neighbours rather than from the next reference picture.</summary>
    internal bool DirectSpatial { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether a reference IDR picture marks itself long-term.</summary>
    internal bool LongTermReference { get; set; }

    /// <summary>Gets or sets the memory management control operations, which make the marking adaptive when there are any.</summary>
    internal H264TestCommand[] Marking { get; init; } = [];

    /// <summary>Gets or sets the slice_qp_delta.</summary>
    internal int QuantiserDelta { get; set; }

    /// <summary>Gets or sets the slice_qs_delta.</summary>
    internal int SwitchingQuantiserDelta { get; set; }

    /// <summary>Gets or sets the sp_for_switch_flag.</summary>
    internal bool SwitchingPredictedForSwitch { get; set; }

    /// <summary>Gets or sets the disable_deblocking_filter_idc.</summary>
    internal int DisableDeblocking { get; set; } = 1;

    /// <summary>Gets or sets the slice_group_change_cycle.</summary>
    internal int ChangeCycle { get; set; }

    /// <summary>Gets or sets the macroblocks in decoding order: a seed for the samples of an I_PCM macroblock, <see cref="Skipped"/>, or <see cref="SwitchingIntra"/>.</summary>
    internal int[] Macroblocks { get; init; } = [];

    /// <summary>Gets or sets the bytes written as the slice data after the header, and after the alignment bits of arithmetic coding, or <see langword="null"/> to write the macroblocks.</summary>
    internal byte[]? RawSliceData { get; init; }

    /// <summary>Gets or sets the explicit prediction weight table, or <see langword="null"/> for none.</summary>
    internal H264TestWeightTable? Weights { get; init; }

    /// <summary>Gets or sets the cabac_init_idc, which arithmetic coded P and B slices carry.</summary>
    internal int ArithmeticInitialisation { get; set; }

    /// <summary>Gets or sets which macroblock pairs are field pairs, when frames are coded as pairs.</summary>
    internal bool[] FieldPairs { get; init; } = [];

    /// <summary>Gets or sets a value indicating whether the slice is written as three data partitions.</summary>
    internal bool Partitioned { get; set; }

    /// <summary>Gets or sets a value indicating whether partition B is left out.</summary>
    internal bool DropPartitionB { get; set; }

    /// <summary>Gets or sets a value indicating whether the slice is followed by an empty partition C.</summary>
    internal bool AddPartitionC { get; set; }

    /// <summary>Gets or sets a value indicating whether partitions B and C carry a slice_id that belongs to another slice.</summary>
    internal bool OtherSliceIdentifierInPartitions { get; set; }

    /// <summary>Gets or sets the colour_plane_id, for streams that code the colour planes separately.</summary>
    internal int ColourPlane { get; set; }

    /// <summary>Gets or sets the slice_id of a partitioned slice.</summary>
    internal int SliceIdentifier { get; set; }

    /// <summary>Gets the luma sample of an I_PCM macroblock.</summary>
    /// <param name="seed">The seed of the macroblock.</param>
    /// <param name="row">The row in the macroblock.</param>
    /// <param name="column">The column in the macroblock.</param>
    /// <returns>The sample, which is never 0.</returns>
    internal static byte LumaOf(int seed, int row, int column)
    {
        if (seed >= FlatBase)
        {
            return (byte)(seed - FlatBase);
        }

        var raw = (seed * SeedStep) + (row * RowStep) + (column * ColumnStep);
        return (byte)((((raw % SampleRange) + SampleRange) % SampleRange) + 1);
    }

    /// <summary>Gets the chroma sample of an I_PCM macroblock.</summary>
    /// <param name="seed">The seed of the macroblock.</param>
    /// <param name="plane">1 for the first chroma plane, 2 for the second.</param>
    /// <param name="row">The row in the macroblock's chroma.</param>
    /// <param name="column">The column in the macroblock's chroma.</param>
    /// <returns>The sample, which is never 0.</returns>
    internal static byte ChromaOf(int seed, int plane, int row, int column) => seed >= FlatBase ? (byte)(seed - FlatBase) : LumaOf(seed + (plane * PairSize), row + 1, column + 1);

    /// <summary>Writes the NAL units of the slice.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <returns>The NAL units: one for a slice, up to three for a partitioned slice.</returns>
    internal byte[][] Build(H264TestSequenceParameterSet sequenceParameterSet, H264TestPictureParameterSet pictureParameterSet)
    {
        var headerBits = new H264BitWriter();
        WriteHeader(headerBits, sequenceParameterSet, pictureParameterSet);
        var type = IsInstantaneousDecodingRefresh ? H264TestNetworkAbstractionLayer.InstantaneousDecodingRefreshSliceType : H264TestNetworkAbstractionLayer.SliceType;
        if (RawSliceData is { } rawSliceData)
        {
            return BuildRaw(headerBits, rawSliceData, type, (sequenceParameterSet, pictureParameterSet));
        }

        if (!Partitioned)
        {
            WriteMacroblocks(headerBits, null, sequenceParameterSet);
            return [H264TestNetworkAbstractionLayer.Wrap(ReferenceIndicator, type, headerBits.FinishWithStopBit())];
        }

        headerBits.WriteUnsignedExponentialGolomb((uint)SliceIdentifier);
        var intra = new H264BitWriter();
        var partitionIdentifier = OtherSliceIdentifierInPartitions ? SliceIdentifier + 1 : SliceIdentifier;
        WritePartitionIdentity(intra, partitionIdentifier, sequenceParameterSet, pictureParameterSet);
        WriteMacroblocks(headerBits, intra, sequenceParameterSet);
        var units = new List<byte[]> { H264TestNetworkAbstractionLayer.Wrap(ReferenceIndicator, H264TestNetworkAbstractionLayer.PartitionAType, headerBits.FinishWithStopBit()) };
        if (!DropPartitionB)
        {
            units.Add(H264TestNetworkAbstractionLayer.Wrap(ReferenceIndicator, H264TestNetworkAbstractionLayer.PartitionBType, intra.FinishWithStopBit()));
        }

        if (AddPartitionC)
        {
            var inter = new H264BitWriter();
            WritePartitionIdentity(inter, partitionIdentifier, sequenceParameterSet, pictureParameterSet);
            units.Add(H264TestNetworkAbstractionLayer.Wrap(ReferenceIndicator, H264TestNetworkAbstractionLayer.PartitionCType, inter.FinishWithStopBit()));
        }

        return [.. units];
    }

    /// <summary>Writes the reference list modification of one list.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="commands">The commands.</param>
    private static void WriteModifications(H264BitWriter bits, H264TestCommand[] commands)
    {
        bits.WriteFlag(commands.Length > 0);
        if (commands.Length == 0)
        {
            return;
        }

        foreach (var command in commands)
        {
            bits.WriteUnsignedExponentialGolomb((uint)command.Operation);
            bits.WriteUnsignedExponentialGolomb((uint)command.First);
        }

        bits.WriteUnsignedExponentialGolomb(EndModification);
    }

    /// <summary>Writes the weights of the references of one list.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="weights">The weights, in the order of the references.</param>
    /// <param name="count">The number of references of the list.</param>
    private static void WriteWeightList(H264BitWriter bits, H264TestWeight[] weights, int count)
    {
        for (var index = 0; index < count; index++)
        {
            var weight = index < weights.Length ? weights[index] : default;
            bits.WriteFlag(weight.HasLuma);
            if (weight.HasLuma)
            {
                bits.WriteSignedExponentialGolomb(weight.LumaWeight);
                bits.WriteSignedExponentialGolomb(weight.LumaOffset);
            }

            bits.WriteFlag(weight.HasChroma);
            if (!weight.HasChroma)
            {
                continue;
            }

            for (var plane = 0; plane < ChromaPlanes; plane++)
            {
                bits.WriteSignedExponentialGolomb(weight.ChromaWeight);
                bits.WriteSignedExponentialGolomb(weight.ChromaOffset);
            }
        }
    }

    /// <summary>Writes the index of the first reference of a list, when the list has more than one and the macroblock uses it.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="used">Whether the macroblock uses the list.</param>
    /// <param name="count">The number of references of the list.</param>
    private static void WriteReferenceIndex(H264BitWriter bits, bool used, int count)
    {
        // Index 0 is the single bit 1 whether it is coded as te(v) or as ue(v).
        if (used && count > 1)
        {
            bits.WriteFlag(true);
        }
    }

    /// <summary>Writes a motion vector difference of zero, when the macroblock uses the list.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="used">Whether the macroblock uses the list.</param>
    private static void WriteZeroVector(H264BitWriter bits, bool used)
    {
        if (!used)
        {
            return;
        }

        bits.WriteSignedExponentialGolomb(0);
        bits.WriteSignedExponentialGolomb(0);
    }

    /// <summary>Writes one memory management control operation.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="command">The operation.</param>
    private static void WriteMarkingCommand(H264BitWriter bits, H264TestCommand command)
    {
        bits.WriteUnsignedExponentialGolomb((uint)command.Operation);
        if (command.HasMarkingArgument)
        {
            bits.WriteUnsignedExponentialGolomb((uint)command.First);
        }

        if (command.HasSecondMarkingArgument)
        {
            bits.WriteUnsignedExponentialGolomb((uint)command.Second);
        }
    }

    /// <summary>Writes the samples of an I_PCM macroblock.</summary>
    /// <param name="target">The writer, which is byte aligned.</param>
    /// <param name="seed">The seed of the samples.</param>
    /// <param name="lumaOnly">Whether to leave out the chroma samples.</param>
    private static void WriteSamples(H264BitWriter target, int seed, bool lumaOnly)
    {
        for (var row = 0; row < BlockCount; row++)
        {
            for (var column = 0; column < BlockCount; column++)
            {
                target.WriteBits(LumaOf(seed, row, column), ByteBits);
            }
        }

        if (lumaOnly)
        {
            return;
        }

        for (var plane = 1; plane <= ChromaPlanes; plane++)
        {
            for (var row = 0; row < ChromaSide; row++)
            {
                for (var column = 0; column < ChromaSide; column++)
                {
                    target.WriteBits(ChromaOf(seed, plane, row, column), ByteBits);
                }
            }
        }
    }

    /// <summary>Writes the fields that tell which slice a partition belongs to.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="partitionIdentifier">The slice_id.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    private void WritePartitionIdentity(H264BitWriter bits, int partitionIdentifier, H264TestSequenceParameterSet sequenceParameterSet, H264TestPictureParameterSet pictureParameterSet)
    {
        bits.WriteUnsignedExponentialGolomb((uint)partitionIdentifier);
        if (sequenceParameterSet.SeparatePlanes)
        {
            bits.WriteBits((uint)ColourPlane, ColourPlaneBits);
        }

        WriteRedundantCount(bits, pictureParameterSet);
    }

    /// <summary>Writes the redundant picture count when the picture parameter set asks for it.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    private void WriteRedundantCount(H264BitWriter bits, H264TestPictureParameterSet pictureParameterSet)
    {
        if (pictureParameterSet.RedundantPictureCountPresent)
        {
            bits.WriteUnsignedExponentialGolomb((uint)RedundantPictureCount);
        }
    }

    /// <summary>Writes the slice header.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    private void WriteHeader(H264BitWriter bits, H264TestSequenceParameterSet sequenceParameterSet, H264TestPictureParameterSet pictureParameterSet)
    {
        bits.WriteUnsignedExponentialGolomb((uint)FirstMacroblock);
        bits.WriteUnsignedExponentialGolomb((uint)Type);
        bits.WriteUnsignedExponentialGolomb((uint)pictureParameterSet.Identifier);
        if (sequenceParameterSet.SeparatePlanes)
        {
            bits.WriteBits((uint)ColourPlane, ColourPlaneBits);
        }

        bits.WriteBits((uint)FrameNumber, sequenceParameterSet.FrameNumberBits);
        WriteStructure(bits, sequenceParameterSet);
        if (IsInstantaneousDecodingRefresh)
        {
            bits.WriteUnsignedExponentialGolomb((uint)InstantaneousDecodingRefreshPictureIdentifier);
        }

        WriteOrderCounts(bits, sequenceParameterSet, pictureParameterSet);
        WriteRedundantCount(bits, pictureParameterSet);
        WriteReferenceLists(bits);
        _count0 = ActiveReferences != 0 ? ActiveReferences : pictureParameterSet.DefaultReferenceCount;
        _count1 = ActiveReferencesList1 != 0 ? ActiveReferencesList1 : pictureParameterSet.DefaultReferenceCountList1;
        WriteWeights(bits, pictureParameterSet);
        if (ReferenceIndicator != 0)
        {
            WriteMarking(bits);
        }

        if (pictureParameterSet.ContextAdaptiveBinaryArithmeticCoding && Type is PredictedType or BidirectionalType or SwitchingPredictedType)
        {
            bits.WriteUnsignedExponentialGolomb((uint)ArithmeticInitialisation);
        }

        bits.WriteSignedExponentialGolomb(QuantiserDelta);
        WriteSwitching(bits);
        WriteDeblocking(bits, pictureParameterSet);
        WriteChangeCycle(bits, sequenceParameterSet, pictureParameterSet);
    }

    /// <summary>Writes the flags that say whether the picture is a field and which one.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    private void WriteStructure(H264BitWriter bits, H264TestSequenceParameterSet sequenceParameterSet)
    {
        if (sequenceParameterSet.FrameMacroblocksOnly)
        {
            return;
        }

        bits.WriteFlag(FieldPicture);
        if (FieldPicture)
        {
            bits.WriteFlag(BottomField);
        }
    }

    /// <summary>Writes the direct prediction flag, the number of active references and the list modifications.</summary>
    /// <param name="bits">The writer.</param>
    private void WriteReferenceLists(H264BitWriter bits)
    {
        var isBidirectional = Type == BidirectionalType;
        if (isBidirectional)
        {
            bits.WriteFlag(DirectSpatial);
        }

        if (Type is not (PredictedType or SwitchingPredictedType or BidirectionalType))
        {
            return;
        }

        var changed = ActiveReferences != 0 || ActiveReferencesList1 != 0;
        bits.WriteFlag(changed);
        if (changed)
        {
            bits.WriteUnsignedExponentialGolomb((uint)(Math.Max(ActiveReferences, 1) - 1));
            if (isBidirectional)
            {
                bits.WriteUnsignedExponentialGolomb((uint)(Math.Max(ActiveReferencesList1, 1) - 1));
            }
        }

        WriteModifications(bits, Modifications);
        if (isBidirectional)
        {
            WriteModifications(bits, ModificationsList1);
        }
    }

    /// <summary>Writes the prediction weight table when the slice carries one.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    private void WriteWeights(H264BitWriter bits, H264TestPictureParameterSet pictureParameterSet)
    {
        var isPredicted = Type is PredictedType or SwitchingPredictedType;
        var carries = Type == BidirectionalType ? pictureParameterSet.WeightedBidirectionalPredictionIndicator == 1 : pictureParameterSet.WeightedPrediction && isPredicted;
        if (!carries || Weights is not { } table)
        {
            return;
        }

        bits.WriteUnsignedExponentialGolomb((uint)table.LumaDenominator);
        bits.WriteUnsignedExponentialGolomb((uint)table.ChromaDenominator);
        WriteWeightList(bits, table.List0, _count0);
        if (Type == BidirectionalType)
        {
            WriteWeightList(bits, table.List1, _count1);
        }
    }

    /// <summary>Writes a 16x16 macroblock with no residual: its type, the first reference and a zero vector difference of each list it uses, and an empty coded block pattern.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="kind">One of <see cref="PredictedList0"/>, <see cref="BidirectionalList0"/>, <see cref="BidirectionalList1"/> and <see cref="BidirectionalBoth"/>.</param>
    private void WriteInterMacroblock(H264BitWriter bits, int kind)
    {
        var usesList0 = kind != BidirectionalList1;
        var usesList1 = kind is BidirectionalList1 or BidirectionalBoth;

        // The four kinds count down from PredictedList0 in the order of the mb_type values 0 to 3.
        bits.WriteUnsignedExponentialGolomb((uint)(PredictedList0 - kind));
        WriteReferenceIndex(bits, usesList0, _count0);
        WriteReferenceIndex(bits, usesList1, _count1);
        WriteZeroVector(bits, usesList0);
        WriteZeroVector(bits, usesList1);
        bits.WriteUnsignedExponentialGolomb(0);
    }

    /// <summary>Writes the slice group change cycle when the picture parameter set has evolving slice groups.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    private void WriteChangeCycle(H264BitWriter bits, H264TestSequenceParameterSet sequenceParameterSet, H264TestPictureParameterSet pictureParameterSet)
    {
        if (!pictureParameterSet.HasChangeCycle)
        {
            return;
        }

        var rate = pictureParameterSet.ChangeRateMinusOne + 1;
        var units = sequenceParameterSet.WidthMacroblocks * sequenceParameterSet.HeightMapUnits;
        bits.WriteBits((uint)ChangeCycle, (int)Math.Ceiling(Math.Log2(((units + rate - 1) / rate) + 1)));
    }

    /// <summary>Writes the picture order count fields of the header.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    private void WriteOrderCounts(H264BitWriter bits, H264TestSequenceParameterSet sequenceParameterSet, H264TestPictureParameterSet pictureParameterSet)
    {
        var hasBottom = pictureParameterSet.BottomFieldOrderPresent && !FieldPicture;
        if (sequenceParameterSet.OrderType == 0)
        {
            bits.WriteBits((uint)OrderLeastSignificantBits, sequenceParameterSet.OrderBits);
            if (hasBottom)
            {
                bits.WriteSignedExponentialGolomb(DeltaOrderBottom);
            }

            return;
        }

        if (sequenceParameterSet.OrderType != 1 || sequenceParameterSet.DeltaAlwaysZero)
        {
            return;
        }

        bits.WriteSignedExponentialGolomb(DeltaOrderZero);
        if (hasBottom)
        {
            bits.WriteSignedExponentialGolomb(DeltaOrderOne);
        }
    }

    /// <summary>Writes the reference picture marking.</summary>
    /// <param name="bits">The writer.</param>
    private void WriteMarking(H264BitWriter bits)
    {
        if (IsInstantaneousDecodingRefresh)
        {
            bits.WriteFlag(false);
            bits.WriteFlag(LongTermReference);
            return;
        }

        bits.WriteFlag(Marking.Length > 0);
        if (Marking.Length == 0)
        {
            return;
        }

        foreach (var command in Marking)
        {
            WriteMarkingCommand(bits, command);
        }

        bits.WriteUnsignedExponentialGolomb(0);
    }

    /// <summary>Writes the fields of SP and SI slices.</summary>
    /// <param name="bits">The writer.</param>
    private void WriteSwitching(H264BitWriter bits)
    {
        if (Type is not (SwitchingPredictedType or SwitchingIntraType))
        {
            return;
        }

        if (Type == SwitchingPredictedType)
        {
            bits.WriteFlag(SwitchingPredictedForSwitch);
        }

        bits.WriteSignedExponentialGolomb(SwitchingQuantiserDelta);
    }

    /// <summary>Writes the deblocking settings.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    private void WriteDeblocking(H264BitWriter bits, H264TestPictureParameterSet pictureParameterSet)
    {
        if (!pictureParameterSet.DeblockingControlPresent)
        {
            return;
        }

        bits.WriteUnsignedExponentialGolomb((uint)DisableDeblocking);
        if (DisableDeblocking == 1)
        {
            return;
        }

        bits.WriteSignedExponentialGolomb(0);
        bits.WriteSignedExponentialGolomb(0);
    }

    /// <summary>Writes the macroblocks.</summary>
    /// <param name="bits">The writer of the slice data, or of partition A.</param>
    /// <param name="intra">The writer of partition B, or <see langword="null"/>.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    private void WriteMacroblocks(H264BitWriter bits, H264BitWriter? intra, H264TestSequenceParameterSet sequenceParameterSet)
    {
        var macroblockAdaptiveFrameField = sequenceParameterSet.MacroblockAdaptiveFrameField && !FieldPicture;
        var firstAddress = FirstMacroblock * (macroblockAdaptiveFrameField ? PairSize : 1);
        var run = 0;
        for (var index = 0; index < Macroblocks.Length; index++)
        {
            if (Macroblocks[index] == Skipped)
            {
                run++;
                continue;
            }

            WriteRun(bits, run);
            var address = firstAddress + index;
            if (macroblockAdaptiveFrameField && IsFieldFlagDue(address, index, run))
            {
                bits.WriteFlag(FieldPairs.Length > address / PairSize && FieldPairs[address / PairSize]);
            }

            run = 0;
            WriteMacroblock(bits, intra, Macroblocks[index], sequenceParameterSet.SeparatePlanes);
        }

        if (run > 0)
        {
            bits.WriteUnsignedExponentialGolomb((uint)run);
        }
    }

    /// <summary>Writes a slice whose data is raw bytes, in one NAL unit or in three partitions.</summary>
    /// <param name="headerBits">The writer that holds the slice header.</param>
    /// <param name="rawSliceData">The bytes.</param>
    /// <param name="type">The NAL unit type of a slice that is not partitioned.</param>
    /// <param name="sets">The sequence and picture parameter sets.</param>
    /// <returns>The NAL units.</returns>
    private byte[][] BuildRaw(H264BitWriter headerBits, byte[] rawSliceData, int type, (H264TestSequenceParameterSet Sequence, H264TestPictureParameterSet Picture) sets)
    {
        if (Partitioned)
        {
            headerBits.WriteUnsignedExponentialGolomb((uint)SliceIdentifier);
        }

        while (sets.Picture.ContextAdaptiveBinaryArithmeticCoding && !headerBits.IsAligned)
        {
            headerBits.WriteFlag(true);
        }

        foreach (var value in rawSliceData)
        {
            headerBits.WriteBits(value, ByteBits);
        }

        if (!Partitioned)
        {
            return [H264TestNetworkAbstractionLayer.Wrap(ReferenceIndicator, type, headerBits.FinishWithStopBit())];
        }

        var units = new List<byte[]> { H264TestNetworkAbstractionLayer.Wrap(ReferenceIndicator, H264TestNetworkAbstractionLayer.PartitionAType, headerBits.FinishWithStopBit()) };
        var partitionTypes = new[] { H264TestNetworkAbstractionLayer.PartitionBType, H264TestNetworkAbstractionLayer.PartitionCType };
        for (var index = 0; index < partitionTypes.Length; index++)
        {
            var bits = new H264BitWriter();
            WritePartitionIdentity(bits, SliceIdentifier, sets.Sequence, sets.Picture);
            foreach (var value in rawSliceData.Reverse())
            {
                bits.WriteBits((byte)(value ^ (index * RawPartitionXor)), ByteBits);
            }

            units.Add(H264TestNetworkAbstractionLayer.Wrap(ReferenceIndicator, partitionTypes[index], bits.FinishWithStopBit()));
        }

        return [.. units];
    }

    /// <summary>Writes the number of skipped macroblocks before a coded one, in the slices that can skip.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="run">The number of skipped macroblocks.</param>
    private void WriteRun(H264BitWriter bits, int run)
    {
        if (Type is PredictedType or SwitchingPredictedType or BidirectionalType)
        {
            bits.WriteUnsignedExponentialGolomb((uint)run);
        }
    }

    /// <summary>Checks whether a macroblock carries the flag that says whether its pair is a field pair: the top one does, and the bottom one does when the top one was skipped.</summary>
    /// <param name="address">The address of the macroblock.</param>
    /// <param name="index">The index of the macroblock in the slice.</param>
    /// <param name="run">The number of macroblocks skipped just before it.</param>
    /// <returns>Whether the flag is written.</returns>
    private bool IsFieldFlagDue(int address, int index, int run) => (address & 1) == 0 || (index > 0 && Macroblocks[index - 1] == Skipped && run > 0);

    /// <summary>Gets the number of macroblock types before the intra types in the type of slice.</summary>
    /// <returns>The offset.</returns>
    private int IntraOffset() => Type switch
    {
        PredictedType or SwitchingPredictedType => PredictedIntraOffset,
        BidirectionalType => BidirectionalIntraOffset,
        SwitchingIntraType => SwitchingIntraOffset,
        _ => 0,
    };

    /// <summary>Writes one macroblock that is not skipped.</summary>
    /// <param name="bits">The writer of the slice data, or of partition A.</param>
    /// <param name="intra">The writer of partition B, or <see langword="null"/>.</param>
    /// <param name="seed">The seed of the samples, or <see cref="SwitchingIntra"/>.</param>
    /// <param name="lumaOnly">Whether the picture codes each colour plane on its own, which leaves out the chroma samples.</param>
    private void WriteMacroblock(H264BitWriter bits, H264BitWriter? intra, int seed, bool lumaOnly)
    {
        if (seed is PredictedList0 or BidirectionalList0 or BidirectionalList1 or BidirectionalBoth)
        {
            WriteInterMacroblock(bits, seed);
            return;
        }

        if (seed == SwitchingIntra)
        {
            bits.WriteUnsignedExponentialGolomb(0);
            for (var block = 0; block < BlockCount; block++)
            {
                bits.WriteFlag(true);
            }

            bits.WriteUnsignedExponentialGolomb(0);
            bits.WriteUnsignedExponentialGolomb(IntraEmptyPattern);
            return;
        }

        bits.WriteUnsignedExponentialGolomb((uint)(IntraOffset() + PulseCodeModulationType));
        var target = intra ?? bits;
        target.AlignWithZeros();
        WriteSamples(target, seed, lumaOnly);
    }
}
