// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Tests;

/// <summary>The settings of an H.265 slice segment header the tests write for a pair of parameter sets.</summary>
/// <param name="sequence">The sequence parameter set the header belongs to.</param>
/// <param name="picture">The picture parameter set the header belongs to.</param>
internal sealed class H265TestSliceHeader(H265TestSequenceParameterSet sequence, H265TestPictureParameterSet picture)
{
    /// <summary>The slice type of B slices.</summary>
    internal const int BidirectionalType = 0;

    /// <summary>The slice type of P slices.</summary>
    internal const int PredictedType = 1;

    /// <summary>The slice type of I slices.</summary>
    internal const int IntraType = 2;

    /// <summary>The bits of colour_plane_id.</summary>
    private const int ColourPlaneBits = 2;

    /// <summary>The bits of a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The most merge candidates.</summary>
    private const int MaximumMerge = 5;

    /// <summary>Gets or sets a value indicating whether this is the first segment of its picture.</summary>
    internal bool First { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the picture is an instantaneous decoding refresh picture, which has no order count or reference sets.</summary>
    internal bool Refresh { get; set; }

    /// <summary>Gets or sets a value indicating whether the NAL unit type is one of the intra random access types, which carry a flag.</summary>
    internal bool RandomAccess { get; set; }

    /// <summary>Gets or sets a value indicating whether the segment continues the slice before it.</summary>
    internal bool Dependent { get; set; }

    /// <summary>Gets or sets a value indicating whether the picture is output, when the picture parameter set carries the flag.</summary>
    internal bool PictureOutput { get; set; } = true;

    /// <summary>Gets or sets the least significant bits of the picture order count.</summary>
    internal int OrderLsb { get; set; }

    /// <summary>Gets or sets the address of the segment's first coding tree block.</summary>
    internal int Address { get; set; }

    /// <summary>Gets or sets the slice type.</summary>
    internal int SliceType { get; set; } = IntraType;

    /// <summary>Gets or sets the index of the short-term set of the sequence parameter set the header picks, or -1 to code one in the header.</summary>
    internal int SharedSet { get; set; }

    /// <summary>Gets or sets the set coded in the header when <see cref="SharedSet"/> is -1.</summary>
    internal H265TestReferencePictureSet? OwnSet { get; set; }

    /// <summary>Gets or sets the number of long-term pictures taken from the sequence parameter set.</summary>
    internal int LongTermFromSequence { get; set; }

    /// <summary>Gets or sets the candidate of the sequence parameter set the long-term pictures pick.</summary>
    internal int LongTermIndex { get; set; }

    /// <summary>Gets or sets the index of the collocated picture in its list.</summary>
    internal int CollocatedIndex { get; set; }

    /// <summary>Gets or sets the number of long-term pictures coded in the header.</summary>
    internal int LongTermInHeader { get; set; }

    /// <summary>Gets or sets a value indicating whether the long-term pictures carry the high bits of their order counts.</summary>
    internal bool LongTermHighBits { get; set; }

    /// <summary>Gets or sets a value indicating whether the sample adaptive offset flags are on.</summary>
    internal bool SampleAdaptiveOffset { get; set; }

    /// <summary>Gets or sets a value indicating whether the header overrides the number of active references.</summary>
    internal bool OverrideReferences { get; set; }

    /// <summary>Gets or sets the active references of list 0, less one, when overridden.</summary>
    internal int ListZeroMinus1 { get; set; }

    /// <summary>Gets or sets the active references of list 1, less one, when overridden.</summary>
    internal int ListOneMinus1 { get; set; }

    /// <summary>Gets or sets a value indicating whether the list 1 motion vector differences are zero in bidirectional blocks.</summary>
    internal bool MotionVectorDifferenceL1Zero { get; set; }

    /// <summary>Gets or sets the length of list 0 the header ends up with, which sets how many modification entries follow.</summary>
    internal int ListZeroLength { get; set; } = 1;

    /// <summary>Gets or sets the length of list 1 the header ends up with.</summary>
    internal int ListOneLength { get; set; } = 1;

    /// <summary>Gets or sets the pictures the slice refers to, which sets the width of the modification entries.</summary>
    internal int TotalCurrent { get; set; } = 1;

    /// <summary>Gets or sets a value indicating whether list 0 is modified.</summary>
    internal bool ModifyListZero { get; set; }

    /// <summary>Gets or sets a value indicating whether list 1 is modified.</summary>
    internal bool ModifyListOne { get; set; }

    /// <summary>Gets or sets a value indicating whether the collocated picture comes from list 0 in a B slice.</summary>
    internal bool CollocatedFromListZero { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the segment carries prediction weights.</summary>
    internal bool Weights { get; set; }

    /// <summary>Gets or sets a value indicating whether the weights have a luma flag set.</summary>
    internal bool WeightLuma { get; set; }

    /// <summary>Gets or sets a value indicating whether the weights have a chroma flag set.</summary>
    internal bool WeightChroma { get; set; }

    /// <summary>Gets or sets the base 2 logarithm of the luma weight denominator.</summary>
    internal int LumaDenominator { get; set; }

    /// <summary>Gets or sets the change from the luma weight denominator to the chroma one.</summary>
    internal int ChromaDenominatorDelta { get; set; }

    /// <summary>Gets or sets a value indicating whether the deblocking settings are overridden.</summary>
    internal bool OverrideDeblocking { get; set; }

    /// <summary>Gets or sets a value indicating whether the override turns deblocking off.</summary>
    internal bool DisableDeblocking { get; set; }

    /// <summary>Gets or sets a value indicating whether the segment lets the loop filters cross slice edges.</summary>
    internal bool FilterAcrossSlices { get; set; }

    /// <summary>Gets or sets a value indicating whether chroma quantiser offsets from the list are on.</summary>
    internal bool ChromaOffsetFromList { get; set; }

    /// <summary>Gets or sets the number of entry points.</summary>
    internal int EntryPoints { get; set; }

    /// <summary>Gets or sets the number of bytes of the slice header extension.</summary>
    internal int ExtensionBytes { get; set; }

    /// <summary>Writes the header, without its NAL unit header.</summary>
    /// <returns>The payload, aligned to a byte.</returns>
    internal byte[] Build()
    {
        var bits = new H264BitWriter();
        bits.WriteFlag(First);
        if (RandomAccess || Refresh)
        {
            bits.WriteFlag(false);
        }

        bits.WriteUnsignedExponentialGolomb((uint)picture.Identifier);
        if (!First)
        {
            WriteAddress(bits);
        }

        if (!(!First && Dependent))
        {
            WriteIndependent(bits);
        }

        WriteEntryPoints(bits);
        if (picture.SliceHeaderExtension)
        {
            bits.WriteUnsignedExponentialGolomb((uint)ExtensionBytes);
            for (var index = 0; index < ExtensionBytes; index++)
            {
                bits.WriteBits(0, ByteBits);
            }
        }

        bits.WriteFlag(true);
        bits.AlignWithZeros();
        return bits.ToArray();
    }

    /// <summary>Writes the modification of one list.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <param name="modify">Whether the list is modified.</param>
    /// <param name="length">The length of the list.</param>
    /// <param name="width">The bits of an entry.</param>
    private static void WriteModification(H264BitWriter bits, bool modify, int length, int width)
    {
        bits.WriteFlag(modify);
        if (!modify)
        {
            return;
        }

        for (var index = 0; index < length; index++)
        {
            bits.WriteBits(0, width);
        }
    }

    /// <summary>Writes the deblocking offsets of an override that does not turn deblocking off.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <param name="disabled">Whether deblocking is off.</param>
    private static void WriteDeblockingOffsets(H264BitWriter bits, bool disabled)
    {
        if (disabled)
        {
            return;
        }

        bits.WriteSignedExponentialGolomb(0);
        bits.WriteSignedExponentialGolomb(0);
    }

    /// <summary>Writes the dependent flag and the address.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteAddress(H264BitWriter bits)
    {
        if (picture.DependentSlices)
        {
            bits.WriteFlag(Dependent);
        }

        var side = 1 << sequence.CodingTreeLog2;
        var count = ((sequence.Width + side - 1) / side) * ((sequence.Height + side - 1) / side);
        bits.WriteBits((uint)Address, BitOperations.Log2((uint)count - 1) + 1);
    }

    /// <summary>Writes the part of the header a dependent segment does not repeat.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteIndependent(H264BitWriter bits)
    {
        bits.WriteBits(0, picture.ExtraSliceBits);
        bits.WriteUnsignedExponentialGolomb((uint)SliceType);
        if (picture.OutputFlagPresent)
        {
            bits.WriteFlag(PictureOutput);
        }

        if (sequence.SeparatePlanes)
        {
            bits.WriteBits(0, ColourPlaneBits);
        }

        if (!Refresh)
        {
            bits.WriteBits((uint)OrderLsb, sequence.OrderBits);
            WriteShortTerm(bits);
            WriteLongTerm(bits);
            if (sequence.TemporalMotion)
            {
                bits.WriteFlag(true);
            }
        }

        if (sequence.SampleAdaptiveOffset)
        {
            bits.WriteFlag(SampleAdaptiveOffset);
            if (sequence.ChromaFormat != 0)
            {
                bits.WriteFlag(SampleAdaptiveOffset);
            }
        }

        WriteInter(bits);
        WriteQuantizationAndFilters(bits);
    }

    /// <summary>Writes the choice of short-term set.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteShortTerm(H264BitWriter bits)
    {
        var count = sequence.ShortTermSets.Length;
        bits.WriteFlag(SharedSet >= 0);
        if (SharedSet < 0)
        {
            (OwnSet ?? new()).Write(bits, count, count);
            return;
        }

        if (count > 1)
        {
            bits.WriteBits((uint)SharedSet, BitOperations.Log2((uint)count - 1) + 1);
        }
    }

    /// <summary>Writes the long-term pictures.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteLongTerm(H264BitWriter bits)
    {
        if (!sequence.LongTerm)
        {
            return;
        }

        if (sequence.LongTermCandidates > 0)
        {
            bits.WriteUnsignedExponentialGolomb((uint)LongTermFromSequence);
        }

        bits.WriteUnsignedExponentialGolomb((uint)LongTermInHeader);
        for (var index = 0; index < LongTermFromSequence + LongTermInHeader; index++)
        {
            WriteLongTermPicture(bits, index < LongTermFromSequence);
        }
    }

    /// <summary>Writes one long-term picture.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <param name="fromSequence">Whether it picks a candidate of the sequence parameter set.</param>
    private void WriteLongTermPicture(H264BitWriter bits, bool fromSequence)
    {
        if (fromSequence)
        {
            var candidates = sequence.LongTermCandidates;
            if (candidates > 1)
            {
                bits.WriteBits((uint)LongTermIndex, BitOperations.Log2((uint)candidates - 1) + 1);
            }
        }
        else
        {
            bits.WriteBits(0, sequence.OrderBits);
            bits.WriteFlag(true);
        }

        bits.WriteFlag(LongTermHighBits);
        if (LongTermHighBits)
        {
            bits.WriteUnsignedExponentialGolomb(1);
        }
    }

    /// <summary>Writes the reference lists, weights and merge candidate count of an inter slice.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteInter(H264BitWriter bits)
    {
        if (SliceType == IntraType)
        {
            return;
        }

        var isB = SliceType == BidirectionalType;
        bits.WriteFlag(OverrideReferences);
        if (OverrideReferences)
        {
            bits.WriteUnsignedExponentialGolomb((uint)ListZeroMinus1);
            if (isB)
            {
                bits.WriteUnsignedExponentialGolomb((uint)ListOneMinus1);
            }
        }

        WriteListModification(bits, isB);
        if (isB)
        {
            bits.WriteFlag(MotionVectorDifferenceL1Zero);
        }

        if (picture.CabacInitialization)
        {
            bits.WriteFlag(false);
        }

        WriteCollocated(bits, isB);
        if (isB ? picture.WeightedBidirectional : picture.WeightedPrediction)
        {
            WriteWeights(bits, isB);
        }

        bits.WriteUnsignedExponentialGolomb(MaximumMerge - 1);
    }

    /// <summary>Writes the list modification flags and entries.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <param name="isB">Whether the slice is a B slice.</param>
    private void WriteListModification(H264BitWriter bits, bool isB)
    {
        if (!picture.ListsModification || TotalCurrent <= 1)
        {
            return;
        }

        var width = BitOperations.Log2((uint)TotalCurrent - 1) + 1;
        WriteModification(bits, ModifyListZero, ListZeroLength, width);
        if (isB)
        {
            WriteModification(bits, ModifyListOne, ListOneLength, width);
        }
    }

    /// <summary>Writes the collocated picture choice.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <param name="isB">Whether the slice is a B slice.</param>
    private void WriteCollocated(H264BitWriter bits, bool isB)
    {
        if (!sequence.TemporalMotion)
        {
            return;
        }

        if (isB)
        {
            bits.WriteFlag(CollocatedFromListZero);
        }

        var length = !isB || CollocatedFromListZero ? ListZeroLength : ListOneLength;
        if (length > 1)
        {
            bits.WriteUnsignedExponentialGolomb((uint)CollocatedIndex);
        }
    }

    /// <summary>Writes the prediction weight table.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <param name="isB">Whether the slice is a B slice.</param>
    private void WriteWeights(H264BitWriter bits, bool isB)
    {
        bits.WriteUnsignedExponentialGolomb((uint)LumaDenominator);
        if (sequence.ChromaFormat != 0)
        {
            bits.WriteSignedExponentialGolomb(ChromaDenominatorDelta);
        }

        WriteWeightList(bits, ListZeroLength);
        if (isB)
        {
            WriteWeightList(bits, ListOneLength);
        }
    }

    /// <summary>Writes the weights of one list.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <param name="length">The length of the list.</param>
    private void WriteWeightList(H264BitWriter bits, int length)
    {
        for (var index = 0; index < length; index++)
        {
            bits.WriteFlag(WeightLuma);
        }

        if (sequence.ChromaFormat != 0)
        {
            for (var index = 0; index < length; index++)
            {
                bits.WriteFlag(WeightChroma);
            }
        }

        for (var index = 0; index < length; index++)
        {
            WriteWeightEntry(bits);
        }
    }

    /// <summary>Writes the weights of one picture.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteWeightEntry(H264BitWriter bits)
    {
        if (WeightLuma)
        {
            bits.WriteSignedExponentialGolomb(1);
            bits.WriteSignedExponentialGolomb(1);
        }

        if (!WeightChroma || sequence.ChromaFormat == 0)
        {
            return;
        }

        for (var component = 0; component < ColourPlaneBits; component++)
        {
            bits.WriteSignedExponentialGolomb(1);
            bits.WriteSignedExponentialGolomb(1);
        }
    }

    /// <summary>Writes the quantiser and loop filter settings.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteQuantizationAndFilters(H264BitWriter bits)
    {
        bits.WriteSignedExponentialGolomb(0);
        if (picture.SliceChromaOffsets)
        {
            bits.WriteSignedExponentialGolomb(0);
            bits.WriteSignedExponentialGolomb(0);
        }

        if (picture.RangeExtension && picture.Extension && picture.OffsetListLength > 0)
        {
            bits.WriteFlag(ChromaOffsetFromList);
        }

        var disabled = WriteDeblockingOverride(bits);
        if (picture.FilterAcrossSlices && (SampleAdaptiveOffset || !disabled))
        {
            bits.WriteFlag(FilterAcrossSlices);
        }
    }

    /// <summary>Writes the deblocking override.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <returns>Whether deblocking ends up off in the segment.</returns>
    private bool WriteDeblockingOverride(H264BitWriter bits)
    {
        var disabled = picture.DeblockingControl && picture.DeblockingDisabled;
        if (!picture.DeblockingControl || !picture.DeblockingOverride)
        {
            return disabled;
        }

        bits.WriteFlag(OverrideDeblocking);
        if (!OverrideDeblocking)
        {
            return disabled;
        }

        bits.WriteFlag(DisableDeblocking);
        WriteDeblockingOffsets(bits, DisableDeblocking);
        return DisableDeblocking;
    }

    /// <summary>Writes the entry points.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteEntryPoints(H264BitWriter bits)
    {
        if (!picture.Tiles && !picture.EntropySync)
        {
            return;
        }

        bits.WriteUnsignedExponentialGolomb((uint)EntryPoints);
        if (EntryPoints == 0)
        {
            return;
        }

        bits.WriteUnsignedExponentialGolomb(ByteBits - 1);
        for (var index = 0; index < EntryPoints; index++)
        {
            bits.WriteBits(1, ByteBits);
        }
    }
}
