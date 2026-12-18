// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.H265;

/// <summary>Reads slice segment headers (7.3.6.1).</summary>
internal static class H265SliceHeaderReader
{
    /// <summary>The most reference pictures in a list.</summary>
    private const int MaximumReferenceIndex = 15;

    /// <summary>The number of merge candidates when none are removed.</summary>
    private const int MaximumMergeCandidates = 5;

    /// <summary>The most long-term pictures a slice header may name.</summary>
    private const int MaximumLongTerm = 32;

    /// <summary>The most entry points a slice header may list.</summary>
    private const int MaximumEntryPoints = 4_096;

    /// <summary>Reads a slice segment header.</summary>
    /// <param name="rawByteSequencePayload">The payload of the NAL unit, without its header and emulation prevention bytes.</param>
    /// <param name="networkAbstractionLayerType">The NAL unit type.</param>
    /// <param name="sets">The parameter sets received so far.</param>
    /// <param name="previous">The header of the slice before this segment, which a dependent segment continues.</param>
    /// <param name="header">Receives the header; what it held is replaced. It must not be <paramref name="previous"/>.</param>
    /// <exception cref="InvalidDataException">The header is damaged or names a parameter set that was not sent.</exception>
    internal static void Read(ReadOnlySpan<byte> rawByteSequencePayload, int networkAbstractionLayerType, H265ParameterSets sets, H265SliceHeader? previous, H265SliceHeader header)
    {
        var reader = new MostSignificantBitReader(rawByteSequencePayload);
        var first = reader.ReadBit();
        var noOutput = H265NetworkAbstractionLayer.IsIntraRandomAccessPoint(networkAbstractionLayerType) && reader.ReadBit();
        var pictureParameterSetIdentifier = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        if (!sets.TryFind(pictureParameterSetIdentifier, out var pictureParameterSet, out var sequenceParameterSet))
        {
            throw new InvalidDataException("A slice names a parameter set that was not sent.");
        }

        var dependent = false;
        var address = 0;
        if (!first)
        {
            dependent = pictureParameterSet.Flags.DependentSlices && reader.ReadBit();
            address = (int)reader.Read(BitHelpers.CeilLog2(sequenceParameterSet.WidthInCodingTreeBlocks * sequenceParameterSet.HeightInCodingTreeBlocks));
        }

        if (dependent)
        {
            header.CopyFrom(previous ?? throw new InvalidDataException("A dependent slice segment has no slice before it."));
        }
        else
        {
            header.Clear();
            ReadIndependent(ref reader, networkAbstractionLayerType, pictureParameterSet, sequenceParameterSet, header);
        }

        var segment = header.Segment;
        ReadEntryPoints(ref reader, pictureParameterSet, segment.EntryPointList);
        SkipExtension(ref reader, pictureParameterSet);
        reader.Skip(1);
        reader.Align();
        if (reader.IsOverrun)
        {
            throw new InvalidDataException("The H.265 slice header is damaged.");
        }

        segment.First = first;
        segment.NoOutputOfPriorPictures = noOutput;
        segment.PictureParameterSetIdentifier = pictureParameterSetIdentifier;
        segment.Dependent = dependent;
        segment.Address = address;
        segment.DataOffset = (int)(reader.BitPosition >> 3);
    }

    /// <summary>Reads the part of the header that a dependent segment does not repeat.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="networkAbstractionLayerType">The NAL unit type.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="header">Receives what is read; the caller fills in the segment.</param>
    private static void ReadIndependent(
        ref MostSignificantBitReader reader,
        int networkAbstractionLayerType,
        H265PictureParameterSet pictureParameterSet,
        H265SequenceParameterSet sequenceParameterSet,
        H265SliceHeader header)
    {
        BitHelpers.Skip(ref reader, pictureParameterSet.ExtraSliceHeaderBits);
        header.SliceType = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        header.PictureOutput = !pictureParameterSet.Flags.OutputFlagPresent || reader.ReadBit();
        if (sequenceParameterSet.SeparatePlanes)
        {
            reader.Skip(H265SliceHeaderBits.ColourPlane);
        }

        if (!H265NetworkAbstractionLayer.IsInstantaneousDecodingRefresh(networkAbstractionLayerType))
        {
            header.PictureOrderCountLeastSignificantBits = (int)reader.Read(sequenceParameterSet.Log2MaximumPictureOrderCountLeastSignificantBits);
            ReadShortTerm(ref reader, sequenceParameterSet, header);
            ReadLongTerm(ref reader, sequenceParameterSet, header.LongTermList);
            header.TemporalMotionVectorPredictor = sequenceParameterSet.Tools.TemporalMotionVectorPredictorEnabled && reader.ReadBit();
        }

        header.SampleAdaptiveOffsetLuma = sequenceParameterSet.Tools.SampleAdaptiveOffsetEnabled && reader.ReadBit();
        header.SampleAdaptiveOffsetChroma = sequenceParameterSet.Tools.SampleAdaptiveOffsetEnabled && sequenceParameterSet.ChromaArrayType != ChromaSampling.Monochrome && reader.ReadBit();
        ReadInterAndQuantization(ref reader, header, pictureParameterSet, sequenceParameterSet);
    }

    /// <summary>Reads the reference list settings, weights, quantiser and loop filter settings.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="header">The header so far, which receives the rest.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    private static void ReadInterAndQuantization(
        ref MostSignificantBitReader reader,
        H265SliceHeader header,
        H265PictureParameterSet pictureParameterSet,
        H265SequenceParameterSet sequenceParameterSet)
    {
        if (header.SliceType != H265SliceType.I)
        {
            ReadReferences(ref reader, header, pictureParameterSet);
            var weighted = header.SliceType == H265SliceType.P ? pictureParameterSet.Flags.WeightedPrediction : pictureParameterSet.Flags.WeightedBidirectionalPrediction;
            if (weighted)
            {
                header.HasWeights = true;
                var counts = new ReferenceListCounts(header.References.NumberReferenceIndexL0, header.SliceType == H265SliceType.B ? header.References.NumberReferenceIndexL1 : 0);
                H265PredictionWeightReader.Read(ref reader, sequenceParameterSet, counts, header.WeightStorage);
            }

            header.References.MaximumMergeCandidate = MaximumMergeCandidates - (int)ExponentialGolomb.ReadUnsigned(ref reader);
        }

        header.Quantization = ReadQuantization(ref reader, pictureParameterSet);
        header.Deblocking = ReadDeblocking(ref reader, pictureParameterSet, header.SampleAdaptiveOffsetLuma || header.SampleAdaptiveOffsetChroma);
    }

    /// <summary>Reads the short-term reference picture set choice.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="header">Receives the set.</param>
    /// <exception cref="InvalidDataException">The index is out of range.</exception>
    private static void ReadShortTerm(ref MostSignificantBitReader reader, H265SequenceParameterSet sequenceParameterSet, H265SliceHeader header)
    {
        var count = sequenceParameterSet.ShortTermSets.Count;
        if (!reader.ReadBit())
        {
            var start = reader.BitPosition;
            var set = header.OwnedShortTerm;
            H265ShortTermReferencePictureSetReader.Read(ref reader, count, count, sequenceParameterSet.ShortTermSets, set);
            set.HeaderBits = (int)(reader.BitPosition - start);
            header.UseOwnedShortTerm();
            return;
        }

        var index = count > 1 ? (int)reader.Read(BitHelpers.CeilLog2(count)) : 0;
        header.UseSharedShortTerm(index < count ? sequenceParameterSet.ShortTermSets[index] : throw new InvalidDataException("A slice picks a short-term reference picture set that does not exist."));
    }

    /// <summary>Reads the long-term reference pictures of the slice.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="entries">Receives the pictures.</param>
    /// <exception cref="InvalidDataException">The slice names too many pictures.</exception>
    private static void ReadLongTerm(ref MostSignificantBitReader reader, H265SequenceParameterSet sequenceParameterSet, List<H265LongTermReference> entries)
    {
        if (!sequenceParameterSet.LongTerm.Present)
        {
            return;
        }

        var candidates = sequenceParameterSet.LongTerm.PictureOrderCountLeastSignificantBits.Length;
        var fromSequenceParameterSet = candidates > 0 ? (int)ExponentialGolomb.ReadUnsigned(ref reader) : 0;
        var total = fromSequenceParameterSet + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        if (total > MaximumLongTerm || fromSequenceParameterSet > candidates)
        {
            throw new InvalidDataException("A slice names too many long-term reference pictures.");
        }

        var cycle = 0;
        for (var index = 0; index < total; index++)
        {
            var named = ReadLongTermIdentity(ref reader, sequenceParameterSet, index < fromSequenceParameterSet);
            var present = reader.ReadBit();
            var delta = present ? (int)ExponentialGolomb.ReadUnsigned(ref reader) : 0;
            cycle = index == 0 || index == fromSequenceParameterSet ? delta : cycle + delta;
            entries.Add(named with { MostSignificantBitsPresent = present, DeltaPictureOrderCountMostSignificantBitsCycle = cycle });
        }
    }

    /// <summary>Reads which long-term picture an entry names.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="fromSequenceParameterSet">Whether the entry picks from the candidates in the sequence parameter set.</param>
    /// <returns>The entry with its low order count bits and used flag; the high order count bits are filled in by the caller.</returns>
    /// <exception cref="InvalidDataException">The index is outside the candidates.</exception>
    private static H265LongTermReference ReadLongTermIdentity(ref MostSignificantBitReader reader, H265SequenceParameterSet sequenceParameterSet, bool fromSequenceParameterSet)
    {
        if (!fromSequenceParameterSet)
        {
            return new((int)reader.Read(sequenceParameterSet.Log2MaximumPictureOrderCountLeastSignificantBits), reader.ReadBit(), false, 0);
        }

        var candidates = sequenceParameterSet.LongTerm.PictureOrderCountLeastSignificantBits.Length;
        var index = candidates > 1 ? (int)reader.Read(BitHelpers.CeilLog2(candidates)) : 0;
        if (index >= candidates)
        {
            throw new InvalidDataException("A long-term picture index is outside the candidates of the sequence parameter set.");
        }

        return new(sequenceParameterSet.LongTerm.PictureOrderCountLeastSignificantBits[index], sequenceParameterSet.LongTerm.Used[index], false, 0);
    }

    /// <summary>Reads the reference list settings.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="header">The header so far, which receives the settings; the merge candidate count is still to be read.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <exception cref="InvalidDataException">A list is too long or the collocated picture is not in its list.</exception>
    private static void ReadReferences(ref MostSignificantBitReader reader, H265SliceHeader header, H265PictureParameterSet pictureParameterSet)
    {
        var isB = header.SliceType == H265SliceType.B;
        var sizes = ReadListSizes(ref reader, isB, pictureParameterSet);
        var total = header.NumberPictureTotalCurrent;
        var references = header.References;
        references.NumberReferenceIndexL0 = sizes.L0;
        references.NumberReferenceIndexL1 = sizes.L1;
        if (pictureParameterSet.Flags.ListsModificationPresent && total > 1)
        {
            references.HasModificationL0 = ReadModification(ref reader, sizes.L0, total, references.ModificationStorageL0);
            references.HasModificationL1 = isB && ReadModification(ref reader, sizes.L1, total, references.ModificationStorageL1);
        }

        references.MotionVectorDifferenceL1Zero = isB && reader.ReadBit();
        references.CabacInitialization = pictureParameterSet.Flags.CabacInitializationPresent && reader.ReadBit();
        if (!header.TemporalMotionVectorPredictor)
        {
            return;
        }

        references.CollocatedFromL0 = !isB || reader.ReadBit();
        references.CollocatedReferenceIndex = ReadCollocatedIndex(ref reader, references.CollocatedFromL0 ? sizes.L0 : sizes.L1);
    }

    /// <summary>Reads the index of the collocated picture in its reference list.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="listSize">The number of pictures in the list.</param>
    /// <returns>The index.</returns>
    /// <exception cref="InvalidDataException">The index is outside the list.</exception>
    private static int ReadCollocatedIndex(ref MostSignificantBitReader reader, int listSize)
    {
        var index = listSize > 1 ? ExponentialGolomb.ReadUnsigned(ref reader) : 0;
        return index < (uint)listSize ? (int)index : throw new InvalidDataException("The collocated reference index is outside its reference list.");
    }

    /// <summary>Reads the number of pictures in each reference list, which a slice may override.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="isB">Whether the slice is a B slice and so has a second list.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <returns>The sizes.</returns>
    /// <exception cref="InvalidDataException">A list is too long.</exception>
    private static ReferenceListCounts ReadListSizes(ref MostSignificantBitReader reader, bool isB, H265PictureParameterSet pictureParameterSet)
    {
        var listZeroCount = pictureParameterSet.NumberReferenceIndexL0Default;
        var listOneCount = isB ? pictureParameterSet.NumberReferenceIndexL1Default : 0;
        if (reader.ReadBit())
        {
            listZeroCount = 1 + (int)ExponentialGolomb.ReadUnsigned(ref reader);
            listOneCount = isB ? 1 + (int)ExponentialGolomb.ReadUnsigned(ref reader) : 0;
        }

        if (listZeroCount > MaximumReferenceIndex || listOneCount > MaximumReferenceIndex)
        {
            throw new InvalidDataException("A reference picture list is too long.");
        }

        return new(listZeroCount, listOneCount);
    }

    /// <summary>Reads the modification of one list: a flag, then an entry for each picture.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="count">The pictures in the list.</param>
    /// <param name="total">The pictures the slice refers to.</param>
    /// <param name="entries">Receives the entries, at least <paramref name="count"/> long.</param>
    /// <returns><see langword="true"/> when the flag is on and the entries were read.</returns>
    private static bool ReadModification(ref MostSignificantBitReader reader, int count, int total, int[] entries)
    {
        if (!reader.ReadBit())
        {
            return false;
        }

        var bits = BitHelpers.CeilLog2(total);
        for (var index = 0; index < count; index++)
        {
            entries[index] = (int)reader.Read(bits);
        }

        return true;
    }

    /// <summary>Reads the quantiser settings.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <returns>The settings.</returns>
    private static H265SliceQuantization ReadQuantization(ref MostSignificantBitReader reader, H265PictureParameterSet pictureParameterSet)
    {
        var quantizer = pictureParameterSet.Quantization.InitialQuantiser + ExponentialGolomb.ReadSigned(ref reader);
        var chromaBlue = 0;
        var chromaRed = 0;
        if (pictureParameterSet.Flags.SliceChromaQuantiserOffsetsPresent)
        {
            chromaBlue = ExponentialGolomb.ReadSigned(ref reader);
            chromaRed = ExponentialGolomb.ReadSigned(ref reader);
        }

        var chromaOffsetEnabled = pictureParameterSet.Range.ChromaQuantiserOffsetListEnabled && reader.ReadBit();
        return new(quantizer, chromaBlue, chromaRed, chromaOffsetEnabled);
    }

    /// <summary>Reads the loop filter settings.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="usesSampleAdaptiveOffset">Whether sample adaptive offset is on in the slice.</param>
    /// <returns>The settings.</returns>
    private static H265SliceDeblocking ReadDeblocking(ref MostSignificantBitReader reader, H265PictureParameterSet pictureParameterSet, bool usesSampleAdaptiveOffset)
    {
        var disabled = pictureParameterSet.Deblocking.Disabled;
        var beta = pictureParameterSet.Deblocking.BetaOffsetDividedBy2;
        var clippingThreshold = pictureParameterSet.Deblocking.ClippingThresholdOffsetDividedBy2;
        if (pictureParameterSet.Deblocking.OverrideEnabled && reader.ReadBit())
        {
            disabled = reader.ReadBit();
            beta = 0;
            clippingThreshold = 0;
            if (!disabled)
            {
                beta = ExponentialGolomb.ReadSigned(ref reader);
                clippingThreshold = ExponentialGolomb.ReadSigned(ref reader);
            }
        }

        var across = pictureParameterSet.Flags.LoopFilterAcrossSlices;
        if (across && (usesSampleAdaptiveOffset || !disabled))
        {
            across = reader.ReadBit();
        }

        return new(disabled, beta, clippingThreshold, across);
    }

    /// <summary>Reads the sizes of the subsets of slice data.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="entries">Receives the size in bytes of each subset but the last.</param>
    /// <exception cref="InvalidDataException">There are too many entry points.</exception>
    private static void ReadEntryPoints(ref MostSignificantBitReader reader, H265PictureParameterSet pictureParameterSet, List<int> entries)
    {
        entries.Clear();
        if (!pictureParameterSet.Tiles.Enabled && !pictureParameterSet.Flags.EntropyCodingSync)
        {
            return;
        }

        var count = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        if (count > MaximumEntryPoints)
        {
            throw new InvalidDataException("An H.265 slice has too many entry points.");
        }

        if (count == 0)
        {
            return;
        }

        var bits = 1 + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        for (var index = 0; index < count; index++)
        {
            entries.Add(1 + (int)reader.Read(bits));
        }
    }

    /// <summary>Skips the slice header extension bytes.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    private static void SkipExtension(ref MostSignificantBitReader reader, H265PictureParameterSet pictureParameterSet)
    {
        if (!pictureParameterSet.Flags.SliceHeaderExtensionPresent)
        {
            return;
        }

        var length = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        BitHelpers.Skip(ref reader, length * H265SliceHeaderBits.Byte);
    }
}
