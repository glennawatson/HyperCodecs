// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using HyperCodecs.Bits;

namespace HyperCodecs.H264;

/// <summary>Reads slice headers.</summary>
internal static class H264SliceHeaderReader
{
    /// <summary>The first slice group map type whose slice groups grow and shrink with the slice group change cycle.</summary>
    private const int FirstEvolvingMapType = 3;

    /// <summary>The last slice group map type whose slice groups grow and shrink with the slice group change cycle.</summary>
    private const int LastEvolvingMapType = 5;

    /// <summary>The bits of the colour plane number.</summary>
    private const int ColourPlaneBits = 2;

    /// <summary>The largest colour plane number.</summary>
    private const int MaxColourPlane = 2;

    /// <summary>The most memory management control operations or list modifications a header may carry.</summary>
    private const int MaxOperations = 66;

    /// <summary>The slice types are coded 0 to 4 and again 5 to 9; the second range says all slices of the picture have the same type.</summary>
    private const int SliceTypeRange = 5;

    /// <summary>The first slice type number that is out of range.</summary>
    private const int SliceTypeLimit = 10;

    /// <summary>The list modification operation that ends the list.</summary>
    private const int LastModificationIndicator = 3;

    /// <summary>The largest list modification operation that carries a number.</summary>
    private const int MaxModificationIndicator = 2;

    /// <summary>The largest memory management control operation.</summary>
    private const int MaxMemoryManagementControlOperation = 6;

    /// <summary>The memory management operation that ends the list.</summary>
    private const int EndOfOperations = 0;

    /// <summary>The memory management operation that marks a short-term picture as unused.</summary>
    private const int MemoryManagementControlOperationShortToUnused = 1;

    /// <summary>The memory management operation that marks a long-term picture as unused.</summary>
    private const int MemoryManagementControlOperationLongToUnused = 2;

    /// <summary>The memory management operation that turns a short-term picture into a long-term one.</summary>
    private const int MemoryManagementControlOperationShortToLong = 3;

    /// <summary>The memory management operation that sets the largest long-term frame index.</summary>
    private const int MemoryManagementControlOperationMaxLongTerm = 4;

    /// <summary>The memory management operation that makes the current picture long-term.</summary>
    private const int MemoryManagementControlOperationCurrentToLong = 6;

    /// <summary>The largest CABAC initialisation number.</summary>
    private const int MaxContextAdaptiveBinaryArithmeticCodingInitialisation = 2;

    /// <summary>The largest weight denominator exponent.</summary>
    private const int MaxLog2Denominator = 7;

    /// <summary>The most pictures in a reference list.</summary>
    private const int MaxReferenceIndex = 32;

    /// <summary>The message of an exception for a header that is damaged.</summary>
    private const string Damaged = "An H.264 slice header is damaged.";

    /// <summary>Reads a slice header.</summary>
    /// <param name="rawByteSequencePayload">The payload of the NAL unit, without its header and emulation prevention bytes.</param>
    /// <param name="networkAbstractionLayerHeader">The NAL unit header byte.</param>
    /// <param name="sets">The parameter sets received so far.</param>
    /// <param name="header">Receives the header; what it held is replaced.</param>
    /// <param name="sequenceParameterSet">Receives the sequence parameter set the slice uses.</param>
    /// <param name="pictureParameterSet">Receives the picture parameter set the slice uses.</param>
    /// <param name="dataBit">Receives the bit index where the slice data starts.</param>
    /// <exception cref="InvalidDataException">The header is damaged or names a parameter set that was not sent.</exception>
    /// <exception cref="NotSupportedException">The slice is a switching slice.</exception>
    internal static void Read(
        ReadOnlySpan<byte> rawByteSequencePayload,
        byte networkAbstractionLayerHeader,
        H264ParameterSets sets,
        H264SliceHeader header,
        out H264SequenceParameterSet sequenceParameterSet,
        out H264PictureParameterSet pictureParameterSet,
        out long dataBit)
    {
        header.Clear();
        var reader = new MostSignificantBitReader(rawByteSequencePayload);
        var isInstantaneousDecodingRefresh = H264NetworkAbstractionLayer.TypeOf(networkAbstractionLayerHeader) == H264NetworkAbstractionLayer.InstantaneousDecodingRefreshSlice;
        var firstMacroblock = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var type = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var pictureParameterSetIdentifier = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        Resolve(sets, pictureParameterSetIdentifier, out sequenceParameterSet, out pictureParameterSet);
        var colourPlane = sequenceParameterSet.SeparateColourPlanes ? (int)reader.Read(ColourPlaneBits) : 0;
        if (type >= SliceTypeLimit || colourPlane > MaxColourPlane)
        {
            throw new InvalidDataException(Damaged);
        }

        var sliceType = type % SliceTypeRange;
        header.Picture = ReadPicture(ref reader, isInstantaneousDecodingRefresh, sequenceParameterSet, pictureParameterSet) with { ColourPlaneIdentifier = colourPlane };
        ReadReferences(ref reader, sliceType, sequenceParameterSet, pictureParameterSet, header.References);
        var networkAbstractionLayerReferenceIndicator = H264NetworkAbstractionLayer.ReferenceIndicatorOf(networkAbstractionLayerHeader);
        if (networkAbstractionLayerReferenceIndicator != 0)
        {
            ReadMarking(ref reader, isInstantaneousDecodingRefresh, header.Marking);
        }

        header.Tail = ReadTail(ref reader, sliceType, sequenceParameterSet, pictureParameterSet);
        if (reader.IsOverrun)
        {
            throw new InvalidDataException("An H.264 slice header is cut short.");
        }

        dataBit = reader.BitPosition;
        header.NetworkAbstractionLayerReferenceIndicator = networkAbstractionLayerReferenceIndicator;
        header.IsInstantaneousDecodingRefresh = isInstantaneousDecodingRefresh;
        header.FirstMacroblock = firstMacroblock;
        header.SliceType = sliceType;
        header.PictureParameterSetIdentifier = pictureParameterSetIdentifier;
    }

    /// <summary>Finds the parameter sets a slice names.</summary>
    /// <param name="sets">The parameter sets received so far.</param>
    /// <param name="pictureParameterSetIdentifier">The number of the picture parameter set.</param>
    /// <param name="sequenceParameterSet">Receives the sequence parameter set.</param>
    /// <param name="pictureParameterSet">Receives the picture parameter set.</param>
    /// <exception cref="InvalidDataException">A set was not sent.</exception>
    private static void Resolve(H264ParameterSets sets, int pictureParameterSetIdentifier, out H264SequenceParameterSet sequenceParameterSet, out H264PictureParameterSet pictureParameterSet)
    {
        pictureParameterSet = sets.GetPictureParameterSet(pictureParameterSetIdentifier) ?? throw new InvalidDataException("An H.264 slice names a picture parameter set that was not sent.");

        // A picture parameter set is only given out when the sequence parameter set it names has been sent.
        sequenceParameterSet = RequiredState.Value(sets.GetSequenceParameterSet(pictureParameterSet.SequenceParameterSetIdentifier));
    }

    /// <summary>Reads the part of the header that names the picture: the frame number, structure and picture order count.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="isInstantaneousDecodingRefresh">Whether the slice is part of an IDR picture.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <returns>What was read.</returns>
    private static H264PictureIdentifier ReadPicture(
        ref MostSignificantBitReader reader,
        bool isInstantaneousDecodingRefresh,
        H264SequenceParameterSet sequenceParameterSet,
        H264PictureParameterSet pictureParameterSet)
    {
        var frameNumber = (int)reader.Read(sequenceParameterSet.Log2MaxFrameNumber);
        var fieldPicture = !sequenceParameterSet.FrameMacroblocksOnly && reader.ReadBit();
        var bottomField = fieldPicture && reader.ReadBit();
        var instantaneousDecodingRefreshPictureIdentifier = isInstantaneousDecodingRefresh ? (int)ExponentialGolomb.ReadUnsigned(ref reader) : 0;
        var pictureOrderCount = ReadPictureOrderCountFields(ref reader, sequenceParameterSet.PictureOrderCount, pictureParameterSet.BottomFieldPictureOrderPresent && !fieldPicture);
        var redundantPictureCount = pictureParameterSet.RedundantPictureCountPresent ? (int)ExponentialGolomb.ReadUnsigned(ref reader) : 0;
        return new(
            frameNumber,
            fieldPicture,
            bottomField,
            instantaneousDecodingRefreshPictureIdentifier,
            pictureOrderCount.LeastSignificantBits,
            pictureOrderCount.DeltaBottom,
            pictureOrderCount.Delta0,
            pictureOrderCount.Delta1,
            redundantPictureCount,
            0);
    }

    /// <summary>Reads the fields that give a picture its order count.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="pictureOrderCount">How the sequence works out the picture order count.</param>
    /// <param name="hasBottomDelta">Whether the header carries an offset for the bottom field.</param>
    /// <returns>What was read.</returns>
    private static H264PictureOrderCountFields ReadPictureOrderCountFields(ref MostSignificantBitReader reader, H264PictureOrderCountSettings pictureOrderCount, bool hasBottomDelta)
    {
        if (pictureOrderCount.Type == 0)
        {
            var leastSignificantBits = (int)reader.Read(pictureOrderCount.Log2MaxLeastSignificantBits);
            return new(leastSignificantBits, hasBottomDelta ? ExponentialGolomb.ReadSigned(ref reader) : 0, 0, 0);
        }

        if (pictureOrderCount.Type != 1 || pictureOrderCount.DeltaAlwaysZero)
        {
            return default;
        }

        var delta0 = ExponentialGolomb.ReadSigned(ref reader);
        return new(0, 0, delta0, hasBottomDelta ? ExponentialGolomb.ReadSigned(ref reader) : 0);
    }

    /// <summary>Reads the part of the header that says which pictures a slice refers to and how it weights them.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="sliceType">The slice type.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="references">Receives what was read; it was emptied.</param>
    /// <exception cref="InvalidDataException">The header is damaged.</exception>
    private static void ReadReferences(
        ref MostSignificantBitReader reader,
        int sliceType,
        H264SequenceParameterSet sequenceParameterSet,
        H264PictureParameterSet pictureParameterSet,
        H264ReferenceSetup references)
    {
        var isB = sliceType == H264SliceHeader.B;
        var isIntra = sliceType is H264SliceHeader.I or H264SliceHeader.SwitchingIntra;
        references.DirectSpatialMotionVectorPrediction = isB && reader.ReadBit();
        if (!isIntra)
        {
            var counts = ReadActiveCounts(ref reader, isB, pictureParameterSet);
            references.NumberReferenceIndexList0 = counts.L0;
            references.NumberReferenceIndexList1 = counts.L1;
            ReadModifications(ref reader, references.ListModificationsList0);
        }

        if (isB)
        {
            ReadModifications(ref reader, references.ListModificationsList1);
        }

        var weighted = isB ? pictureParameterSet.WeightedBidirectionalPredictionIndicator == 1 : pictureParameterSet.WeightedPrediction && !isIntra;
        references.HasWeights = weighted;
        if (!weighted)
        {
            return;
        }

        ReadWeights(ref reader, isB, new(references.NumberReferenceIndexList0, references.NumberReferenceIndexList1), sequenceParameterSet.ChromaArrayType, references.WeightStorage);
    }

    /// <summary>Reads the numbers of pictures in the reference lists, which a slice may change from the picture parameter set's.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="isB">Whether the slice is a B slice.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <returns>The numbers for list 0 and list 1.</returns>
    /// <exception cref="InvalidDataException">A number is too big.</exception>
    private static ReferenceListCounts ReadActiveCounts(ref MostSignificantBitReader reader, bool isB, H264PictureParameterSet pictureParameterSet)
    {
        var list0 = pictureParameterSet.NumberReferenceIndexList0Default;
        var list1 = isB ? pictureParameterSet.NumberReferenceIndexList1Default : 0;
        if (reader.ReadBit())
        {
            list0 = 1 + (int)ExponentialGolomb.ReadUnsigned(ref reader);
            list1 = isB ? 1 + (int)ExponentialGolomb.ReadUnsigned(ref reader) : 0;
        }

        if (list0 > MaxReferenceIndex || list1 > MaxReferenceIndex)
        {
            throw new InvalidDataException(Damaged);
        }

        return new(list0, list1);
    }

    /// <summary>Reads the reference list modification of one list.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="operations">Receives the operations, which stay empty when the list is not modified.</param>
    /// <exception cref="InvalidDataException">The header is damaged.</exception>
    private static void ReadModifications(ref MostSignificantBitReader reader, List<H264ReferenceModification> operations)
    {
        if (!reader.ReadBit())
        {
            return;
        }

        while (true)
        {
            var indicator = (int)ExponentialGolomb.ReadUnsigned(ref reader);
            if (indicator == LastModificationIndicator)
            {
                return;
            }

            if (indicator > MaxModificationIndicator || operations.Count > MaxOperations || reader.IsOverrun)
            {
                throw new InvalidDataException(Damaged);
            }

            operations.Add(new(indicator, (int)ExponentialGolomb.ReadUnsigned(ref reader)));
        }
    }

    /// <summary>Reads the table of explicit prediction weights.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="isB">Whether the slice is a B slice.</param>
    /// <param name="counts">The numbers of pictures in the reference lists.</param>
    /// <param name="chromaArrayType">The type of colour array.</param>
    /// <param name="table">Receives the table; it was emptied.</param>
    /// <exception cref="InvalidDataException">The header is damaged.</exception>
    private static void ReadWeights(ref MostSignificantBitReader reader, bool isB, ReferenceListCounts counts, int chromaArrayType, H264WeightTable table)
    {
        var lumaDenominator = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var chromaDenominator = chromaArrayType != 0 ? (int)ExponentialGolomb.ReadUnsigned(ref reader) : 0;
        if (lumaDenominator > MaxLog2Denominator || chromaDenominator > MaxLog2Denominator)
        {
            throw new InvalidDataException(Damaged);
        }

        table.LumaLog2Denominator = lumaDenominator;
        table.ChromaLog2Denominator = chromaDenominator;
        ReadWeightList(ref reader, counts.L0, new(lumaDenominator, chromaDenominator, chromaArrayType), table.List0);
        if (isB)
        {
            ReadWeightList(ref reader, counts.L1, new(lumaDenominator, chromaDenominator, chromaArrayType), table.List1);
        }
    }

    /// <summary>Reads the weights of one reference list.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="count">The pictures in the list.</param>
    /// <param name="format">The denominators of the weights and the type of colour array.</param>
    /// <param name="weights">Receives the weights.</param>
    private static void ReadWeightList(ref MostSignificantBitReader reader, int count, H264WeightFormat format, List<H264Weight> weights)
    {
        for (var index = 0; index < count; index++)
        {
            var hasLuma = reader.ReadBit();
            var lumaWeight = hasLuma ? ExponentialGolomb.ReadSigned(ref reader) : 1 << format.LumaDenominator;
            var lumaOffset = hasLuma ? ExponentialGolomb.ReadSigned(ref reader) : 0;
            var hasChroma = format.ChromaArrayType != 0 && reader.ReadBit();
            var chroma = hasChroma ? ReadChromaWeights(ref reader) : H264ChromaWeights.Default(format.ChromaDenominator);
            weights.Add(new(lumaWeight, lumaOffset, chroma.BlueWeight, chroma.BlueOffset, chroma.RedWeight, chroma.RedOffset, hasLuma, hasChroma));
        }
    }

    /// <summary>Reads the chroma weights and offsets of one reference picture.</summary>
    /// <param name="reader">The bits.</param>
    /// <returns>What was read.</returns>
    private static H264ChromaWeights ReadChromaWeights(ref MostSignificantBitReader reader)
    {
        var blueWeight = ExponentialGolomb.ReadSigned(ref reader);
        var blueOffset = ExponentialGolomb.ReadSigned(ref reader);
        var redWeight = ExponentialGolomb.ReadSigned(ref reader);
        var redOffset = ExponentialGolomb.ReadSigned(ref reader);
        return new(blueWeight, blueOffset, redWeight, redOffset);
    }

    /// <summary>Reads the decoded reference picture marking.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="isInstantaneousDecodingRefresh">Whether the slice is part of an IDR picture.</param>
    /// <param name="marking">Receives the marking, which was emptied.</param>
    /// <exception cref="InvalidDataException">The header is damaged.</exception>
    private static void ReadMarking(ref MostSignificantBitReader reader, bool isInstantaneousDecodingRefresh, H264Marking marking)
    {
        if (isInstantaneousDecodingRefresh)
        {
            marking.NoOutputOfPriorPictures = reader.ReadBit();
            marking.LongTermReference = reader.ReadBit();
            return;
        }

        if (!reader.ReadBit())
        {
            return;
        }

        var operations = marking.OperationList;
        while (true)
        {
            var operation = (int)ExponentialGolomb.ReadUnsigned(ref reader);
            if (operation == EndOfOperations)
            {
                marking.Adaptive = true;
                return;
            }

            if (operation > MaxMemoryManagementControlOperation || operations.Count > MaxOperations || reader.IsOverrun)
            {
                throw new InvalidDataException(Damaged);
            }

            operations.Add(ReadOperation(ref reader, operation));
        }
    }

    /// <summary>Reads the numbers that follow a memory management control operation.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="operation">The operation.</param>
    /// <returns>The operation with its numbers.</returns>
    private static H264MemoryManagementControlOperation ReadOperation(ref MostSignificantBitReader reader, int operation)
    {
        var difference = operation is MemoryManagementControlOperationShortToUnused or MemoryManagementControlOperationShortToLong ? (int)ExponentialGolomb.ReadUnsigned(ref reader) : 0;
        var longTermPictureNumber = operation == MemoryManagementControlOperationLongToUnused ? (int)ExponentialGolomb.ReadUnsigned(ref reader) : 0;
        var longTermFrameIndex = operation is MemoryManagementControlOperationShortToLong or MemoryManagementControlOperationMaxLongTerm or MemoryManagementControlOperationCurrentToLong
            ? (int)ExponentialGolomb.ReadUnsigned(ref reader)
            : 0;
        return new(operation, difference, longTermPictureNumber, longTermFrameIndex);
    }

    /// <summary>Reads the end of the header: the CABAC initialisation, the quantiser change and the deblocking control.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="sliceType">The slice type.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <returns>What was read.</returns>
    /// <exception cref="InvalidDataException">The header is damaged.</exception>
    private static H264SliceTail ReadTail(ref MostSignificantBitReader reader, int sliceType, H264SequenceParameterSet sequenceParameterSet, H264PictureParameterSet pictureParameterSet)
    {
        var isIntra = sliceType is H264SliceHeader.I or H264SliceHeader.SwitchingIntra;
        var contextAdaptiveBinaryArithmeticCodingInitialisation = pictureParameterSet.ContextAdaptiveBinaryArithmeticCoding && !isIntra ? (int)ExponentialGolomb.ReadUnsigned(ref reader) : 0;
        var quantiserDelta = ExponentialGolomb.ReadSigned(ref reader);
        if (contextAdaptiveBinaryArithmeticCodingInitialisation > MaxContextAdaptiveBinaryArithmeticCodingInitialisation
            || !H264Layout.IsQuantizer(pictureParameterSet.PictureInitialisationQuantiser + quantiserDelta, sequenceParameterSet.QuantiserBitDepthOffsetLuma))
        {
            throw new InvalidDataException(Damaged);
        }

        var switching = sliceType == H264SliceHeader.SwitchingPredicted && reader.ReadBit();
        var switchingDelta = ReadSwitchingQuantiserDelta(ref reader, sliceType, pictureParameterSet.PictureInitialisationSwitchingQuantiser);
        var deblocking = pictureParameterSet.DeblockingControlPresent ? ReadDeblocking(ref reader) : default;
        var cycle = ReadChangeCycle(ref reader, sequenceParameterSet, pictureParameterSet);
        return new(contextAdaptiveBinaryArithmeticCodingInitialisation, quantiserDelta, deblocking.Disable, deblocking.AlphaDividedBy2, deblocking.BetaDividedBy2, switching, switchingDelta, cycle);
    }

    /// <summary>Reads the quantiser change for an SP or SI slice.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="sliceType">The slice type.</param>
    /// <param name="initialQuantiser">The initial switching quantiser from the picture parameter set.</param>
    /// <returns>The quantiser change, or 0 for other slice types.</returns>
    /// <exception cref="InvalidDataException">The resulting switching quantiser is invalid.</exception>
    private static int ReadSwitchingQuantiserDelta(ref MostSignificantBitReader reader, int sliceType, int initialQuantiser)
    {
        if (sliceType is not (H264SliceHeader.SwitchingPredicted or H264SliceHeader.SwitchingIntra))
        {
            return 0;
        }

        var delta = ExponentialGolomb.ReadSigned(ref reader);
        if ((long)initialQuantiser + delta is < 0 or >= H264Layout.QuantiserRange)
        {
            throw new InvalidDataException(Damaged);
        }

        return delta;
    }

    /// <summary>Reads the deblocking filter control of a slice header.</summary>
    /// <param name="reader">The bits.</param>
    /// <returns>What was read.</returns>
    private static DeblockingControl ReadDeblocking(ref MostSignificantBitReader reader)
    {
        var disable = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var alpha = disable != 1 ? ExponentialGolomb.ReadSigned(ref reader) : 0;
        var beta = disable != 1 ? ExponentialGolomb.ReadSigned(ref reader) : 0;
        return new(disable, alpha, beta);
    }

    /// <summary>Reads the slice group change cycle, which slice groups that grow and shrink carry in every slice header.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <returns>The cycle, or 0 when the picture does not use evolving slice groups.</returns>
    private static int ReadChangeCycle(ref MostSignificantBitReader reader, H264SequenceParameterSet sequenceParameterSet, H264PictureParameterSet pictureParameterSet)
    {
        if (pictureParameterSet.SliceGroups is not { MapType: >= FirstEvolvingMapType and <= LastEvolvingMapType } groups)
        {
            return 0;
        }

        var mapUnits = sequenceParameterSet.WidthInMacroblocks * sequenceParameterSet.HeightInMapUnits;
        var steps = ((mapUnits + groups.ChangeRate - 1) / groups.ChangeRate) + 1;
        var bits = BitOperations.Log2((uint)(steps - 1)) + 1;
        return (int)reader.Read(bits);
    }

    /// <summary>The deblocking filter control of a slice header.</summary>
    /// <param name="Disable">What the filter does at the slice's edges.</param>
    /// <param name="AlphaDividedBy2">The offset of the filter strength, divided by 2.</param>
    /// <param name="BetaDividedBy2">The offset of the filter threshold, divided by 2.</param>
    private readonly record struct DeblockingControl(int Disable, int AlphaDividedBy2, int BetaDividedBy2);
}
