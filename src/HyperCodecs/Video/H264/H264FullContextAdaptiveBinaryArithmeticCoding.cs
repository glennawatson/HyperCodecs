// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.H264;

/// <summary>Reads the syntax elements of the macroblock layer coded with CABAC (clause 9.3 of ITU-T H.264).</summary>
[DebuggerDisplay("H264FullContextAdaptiveBinaryArithmeticCoding: bit {Engine.BitPosition}")]
internal sealed class H264FullContextAdaptiveBinaryArithmeticCoding : H264FullEntropy
{
    /// <summary>The count two: a double weight, a doubling step, or a shift or distance of two.</summary>
    private const int Twice = 2;

    /// <summary>The count three: a triple weight, or a shift or distance of three.</summary>
    private const int Thrice = 3;

    /// <summary>The count four: a weight, a shift or a distance of four, such as the width of a 4x4 block.</summary>
    private const int Fourfold = 4;

    /// <summary>The count five: a weight or shift of five.</summary>
    private const int Fivefold = 5;

    /// <summary>The count six: the number of quantiser steps in a doubling of the step size, or a shift of six.</summary>
    private const int Sixfold = 6;

    /// <summary>The count seven: a rounding or a mask.</summary>
    private const int Sevenfold = 7;

    /// <summary>The first context of the macroblock type prefix of SI slices.</summary>
    private const int SwitchingTypeBase = 0;

    /// <summary>The first context of the macroblock type of I slices.</summary>
    private const int IntraTypeBase = 3;

    /// <summary>The first context of the macroblock type of P slices.</summary>
    private const int PredictedTypeBase = 14;

    /// <summary>The first context of the intra macroblock type that follows a P slice prefix.</summary>
    private const int PredictedIntraBase = 17;

    /// <summary>The first context of the sub-macroblock type of P slices.</summary>
    private const int PredictedSubTypeBase = 21;

    /// <summary>The first context of the macroblock type of B slices.</summary>
    private const int BidirectionalTypeBase = 27;

    /// <summary>The first context of the intra macroblock type that follows a B slice prefix.</summary>
    private const int BidirectionalIntraBase = 32;

    /// <summary>The first context of the sub-macroblock type of B slices.</summary>
    private const int BidirectionalSubTypeBase = 36;

    /// <summary>The first context of mb_skip_flag in P slices.</summary>
    private const int PredictedSkipBase = 11;

    /// <summary>The first context of mb_skip_flag in B slices.</summary>
    private const int BidirectionalSkipBase = 24;

    /// <summary>The first context of ref_idx.</summary>
    private const int ReferenceIndexBase = 54;

    /// <summary>The first context of mb_qp_delta.</summary>
    private const int QuantiserDeltaBase = 60;

    /// <summary>The first context of intra_chroma_pred_mode.</summary>
    private const int ChromaModeBase = 64;

    /// <summary>The context of prev_intra4x4_pred_mode_flag.</summary>
    private const int PreviousModeContext = 68;

    /// <summary>The context of rem_intra4x4_pred_mode.</summary>
    private const int RemainingModeContext = 69;

    /// <summary>The first context of mb_field_decoding_flag.</summary>
    private const int FieldFlagBase = 70;

    /// <summary>The first context of the luma part of coded_block_pattern.</summary>
    private const int PatternLumaBase = 73;

    /// <summary>The first context of the chroma part of coded_block_pattern.</summary>
    private const int PatternChromaBase = 77;

    /// <summary>The first context of transform_size_8x8_flag.</summary>
    private const int Transform8x8Base = 399;

    /// <summary>The first context of the horizontal motion vector difference.</summary>
    private const int MotionHorizontalBase = 40;

    /// <summary>The first context of the vertical motion vector difference.</summary>
    private const int MotionVerticalBase = 47;

    /// <summary>The largest magnitude the unary prefix of a motion vector difference codes before its suffix.</summary>
    private const int MotionPrefixLimit = 9;

    /// <summary>The order of the Exp-Golomb suffix of a motion vector difference.</summary>
    private const int MotionSuffixOrder = 3;

    /// <summary>The largest prefix of coeff_abs_level_minus1 before its suffix.</summary>
    private const int LevelPrefixLimit = 14;

    /// <summary>The sum of neighbouring motion vector differences above which the context moves to its last step.</summary>
    private const int MotionFarSum = 32;

    /// <summary>The sum of neighbouring motion vector differences from which the context moves to its middle step.</summary>
    private const int MotionNearSum = 3;

    /// <summary>The most a reference index may be, which keeps a damaged stream from reading on without end.</summary>
    private const int MaxReferenceIndex = 32;

    /// <summary>The most bypass bins an Exp-Golomb suffix may have, which keeps a damaged stream from reading on without end.</summary>
    private const int MaxSuffixBits = 24;

    /// <summary>The block categories of luma and chroma that code 8x8 blocks.</summary>
    private const int FirstEightByEight = 5;

    /// <summary>The block category of the 8x8 blocks of the first chroma plane when it is coded like luma.</summary>
    private const int FirstChromaPlaneEightByEight = 9;

    /// <summary>The block category of the 8x8 blocks of the second chroma plane when it is coded like luma.</summary>
    private const int SecondChromaPlaneEightByEight = 13;

    /// <summary>The block category of the average levels of the first chroma plane when it is coded like luma.</summary>
    private const int FirstChromaPlaneAverage = 6;

    /// <summary>The block category of the average levels of the second chroma plane when it is coded like luma.</summary>
    private const int SecondChromaPlaneAverage = 10;

    /// <summary>The macroblock type of I_PCM.</summary>
    private const int IntraPulseCodeModulationType = 25;

    /// <summary>The amount the type of an Intra16x16 macroblock grows when its luma has coded levels.</summary>
    private const int LumaCodedOffset = 12;

    /// <summary>The amount the type of an Intra16x16 macroblock grows for each step of its coded chroma.</summary>
    private const int ChromaCodedOffset = 4;

    /// <summary>The number of macroblock types of P slices before the intra types.</summary>
    private const int PredictedIntraOffset = 5;

    /// <summary>The four bits that start the longer macroblock types of B slices count up to this value for the types that need no more bits.</summary>
    private const int BidirectionalShortBits = 8;

    /// <summary>The first macroblock type of B slices that the four bits give.</summary>
    private const int FirstBidirectionalPair = 3;

    /// <summary>The four bits of the macroblock type of a B slice that say the macroblock is intra.</summary>
    private const int BidirectionalIntraBits = 13;

    /// <summary>The four bits of the macroblock type of a B slice that say it is the last of the paired partition types.</summary>
    private const int BidirectionalLastPairBits = 14;

    /// <summary>The four bits of the macroblock type of a B slice that say it has four 8x8 partitions.</summary>
    private const int BidirectionalPartitionsBits = 15;

    /// <summary>The last macroblock type of B slices that has two partitions.</summary>
    private const int LastPairedType = 11;

    /// <summary>The amount subtracted from the five bits of a long macroblock type of a B slice.</summary>
    private const int BidirectionalPairShift = 4;

    /// <summary>The first sub-macroblock type of B slices that needs more than two bins.</summary>
    private const int SubTypeFirstGroup = 3;

    /// <summary>The first of the last two sub-macroblock types of B slices.</summary>
    private const int SubTypeLastGroup = 11;

    /// <summary>The amount the sub-macroblock type of B slices grows for its second group.</summary>
    private const int SubTypeSecondGroupOffset = 4;

    /// <summary>The most quantiser change steps a damaged stream may code.</summary>
    private const int MaxQuantiserSteps = 200;

    /// <summary>Gets the arithmetic decoder.</summary>
    internal H264FullContextAdaptiveBinaryArithmeticCodingEngine Engine { get; } = new();

    /// <inheritdoc/>
    internal override bool IsContextAdaptiveBinaryArithmeticCoding => true;

    /// <inheritdoc/>
    internal override bool IsOverrun => Engine.IsOverrun;

    /// <summary>Starts the slice data: initialises the contexts and the arithmetic decoder.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="data">The payload of the slice.</param>
    /// <param name="length">The bytes of the payload.</param>
    /// <param name="bitPosition">The bit where the slice data starts.</param>
    internal void Begin(H264FullSlice slice, byte[] data, int length, long bitPosition)
    {
        var aligned = (bitPosition + Sevenfold) & ~(long)Sevenfold;
        H264ContextAdaptiveBinaryArithmeticCodingContexts.Initialize(
            Engine.Contexts,
            slice.IsIntraSlice,
            slice.Header.Tail.ContextAdaptiveBinaryArithmeticCodingInitialisationIndicator,
            slice.Quantiser);
        Engine.Start(data, length, aligned);
    }

    /// <summary>Reads mb_skip_flag.</summary>
    /// <param name="slice">The slice.</param>
    /// <returns>Whether the macroblock is skipped.</returns>
    internal bool ReadSkipFlag(H264FullSlice slice)
    {
        var left = NeighbourAddress(slice, -1, 0);
        var above = NeighbourAddress(slice, 0, -1);
        var increment = (left >= 0 && !slice.Picture.Skipped[left] ? 1 : 0) + (above >= 0 && !slice.Picture.Skipped[above] ? 1 : 0);
        var baseContext = slice.IsBidirectional ? BidirectionalSkipBase : PredictedSkipBase;
        return Engine.DecodeDecision(baseContext + increment) != 0;
    }

    /// <summary>Reads end_of_slice_flag.</summary>
    /// <returns>Whether the slice ends.</returns>
    internal bool ReadEndOfSlice() => Engine.DecodeTerminate() != 0;

    /// <inheritdoc/>
    internal override int ReadMacroblockType(H264FullSlice slice)
    {
        if (slice.Header.SliceType == H264SliceHeader.SwitchingIntra)
        {
            var left = NeighbourAddress(slice, -1, 0);
            var above = NeighbourAddress(slice, 0, -1);
            var increment = (left >= 0 && slice.Picture.Kind[left] != H264FullKind.SwitchingIntra ? 1 : 0)
                + (above >= 0 && slice.Picture.Kind[above] != H264FullKind.SwitchingIntra ? 1 : 0);
            return Engine.DecodeDecision(SwitchingTypeBase + increment) == 0 ? 0 : 1 + ReadIntraType(slice, IntraTypeBase, true);
        }

        if (slice.IsIntraSlice)
        {
            return ReadIntraType(slice, IntraTypeBase, true);
        }

        return slice.IsBidirectional ? ReadBidirectionalType(slice) : ReadPredictedType(slice);
    }

    /// <inheritdoc/>
    internal override int ReadSubMacroblockType(H264FullSlice slice)
    {
        if (!slice.IsBidirectional)
        {
            if (Engine.DecodeDecision(PredictedSubTypeBase) != 0)
            {
                return 0;
            }

            if (Engine.DecodeDecision(PredictedSubTypeBase + 1) == 0)
            {
                return 1;
            }

            return Engine.DecodeDecision(PredictedSubTypeBase + Twice) != 0 ? Twice : Thrice;
        }

        return ReadBidirectionalSubType();
    }

    /// <inheritdoc/>
    internal override bool ReadTransform8x8Flag(H264FullSlice slice)
    {
        var left = NeighbourAddress(slice, -1, 0);
        var above = NeighbourAddress(slice, 0, -1);
        var increment = (left >= 0 && slice.Picture.Transform8x8[left] ? 1 : 0) + (above >= 0 && slice.Picture.Transform8x8[above] ? 1 : 0);
        return Engine.DecodeDecision(Transform8x8Base + increment) != 0;
    }

    /// <inheritdoc/>
    internal override int ReadIntraMode(H264FullSlice slice)
    {
        if (Engine.DecodeDecision(PreviousModeContext) != 0)
        {
            return -1;
        }

        var mode = Engine.DecodeDecision(RemainingModeContext);
        mode |= Engine.DecodeDecision(RemainingModeContext) << 1;
        mode |= Engine.DecodeDecision(RemainingModeContext) << 2;
        return mode;
    }

    /// <inheritdoc/>
    internal override int ReadIntraChromaMode(H264FullSlice slice)
    {
        var left = NeighbourAddress(slice, -1, 0);
        var above = NeighbourAddress(slice, 0, -1);
        var increment = (UsesChromaMode(slice, left) ? 1 : 0) + (UsesChromaMode(slice, above) ? 1 : 0);
        if (Engine.DecodeDecision(ChromaModeBase + increment) == 0)
        {
            return 0;
        }

        if (Engine.DecodeDecision(ChromaModeBase + Thrice) == 0)
        {
            return 1;
        }

        return Engine.DecodeDecision(ChromaModeBase + Thrice) == 0 ? Twice : Thrice;
    }

    /// <inheritdoc/>
    internal override int ReadReferenceIndex(H264FullSlice slice, int list, int x, int y, int maximum)
    {
        var left = H264FullNeighbours.Locate(slice, x - 1, y, H264Picture.LumaSize, H264Picture.LumaSize);
        var above = H264FullNeighbours.Locate(slice, x, y - 1, H264Picture.LumaSize, H264Picture.LumaSize);
        var increment = (ReferenceIndexCondition(slice, list, left) ? 1 : 0) + (ReferenceIndexCondition(slice, list, above) ? Twice : 0);
        return Engine.DecodeDecision(ReferenceIndexBase + increment) == 0 ? 0 : ReadReferenceIndexTail();
    }

    /// <inheritdoc/>
    internal override int ReadMotionVectorDifference(H264FullSlice slice, int list, int x, int y, int component)
    {
        var baseContext = component == 0 ? MotionHorizontalBase : MotionVerticalBase;
        var sum = NeighbourDifference(slice, list, x - 1, y, component) + NeighbourDifference(slice, list, x, y - 1, component);
        if (Engine.DecodeDecision(baseContext + MotionIncrement(sum)) == 0)
        {
            return 0;
        }

        var magnitude = 1;
        var context = baseContext + Thrice;
        while (magnitude < MotionPrefixLimit && Engine.DecodeDecision(context) != 0)
        {
            magnitude++;
            context = baseContext + Math.Min(magnitude + Twice, Sixfold);
        }

        if (magnitude >= MotionPrefixLimit)
        {
            magnitude += ReadExponentialGolomb(MotionSuffixOrder);
        }

        return Engine.DecodeBypass() != 0 ? -magnitude : magnitude;
    }

    /// <inheritdoc/>
    internal override int ReadCodedBlockPattern(H264FullSlice slice, bool isIntra)
    {
        var address = slice.Macroblock.Address;
        var pattern = 0;
        for (var block = 0; block < H264FullPicture.QuartersPerMacroblock; block++)
        {
            var x = (block & 1) << 3;
            var y = (block >> 1) << 3;
            var left = PatternCondition(slice, H264FullNeighbours.Locate(slice, x - 1, y, H264Picture.LumaSize, H264Picture.LumaSize));
            var above = PatternCondition(slice, H264FullNeighbours.Locate(slice, x, y - 1, H264Picture.LumaSize, H264Picture.LumaSize));
            if (Engine.DecodeDecision(PatternLumaBase + left + (Twice * above)) != 0)
            {
                pattern |= 1 << block;
            }

            slice.Picture.CodedBlockPattern[address] = (byte)pattern;
        }

        return slice.ChromaArrayType is 1 or Twice ? pattern | (ReadChromaPattern(slice) << 4) : pattern;
    }

    /// <inheritdoc/>
    internal override int ReadQuantiserDelta(H264FullSlice slice)
    {
        if (Engine.DecodeDecision(QuantiserDeltaBase + (slice.PreviousQuantiserChanged ? 1 : 0)) == 0)
        {
            return 0;
        }

        var steps = 1;
        var context = QuantiserDeltaBase + Twice;
        while (Engine.DecodeDecision(context) != 0)
        {
            steps++;
            context = QuantiserDeltaBase + Thrice;
            if (steps > MaxQuantiserSteps)
            {
                throw new InvalidDataException("An H.264 quantiser change is not valid.");
            }
        }

        var magnitude = (steps + 1) >> 1;
        return (steps & 1) != 0 ? magnitude : -magnitude;
    }

    /// <summary>Reads mb_field_decoding_flag.</summary>
    /// <param name="slice">The slice.</param>
    /// <returns>The flag.</returns>
    internal bool ReadFieldDecodingFlag(H264FullSlice slice)
    {
        var macroblock = slice.Macroblock;
        var increment = (macroblock.AddressA >= 0 && slice.Picture.FieldMacroblock[macroblock.AddressA] ? 1 : 0)
            + (macroblock.AddressB >= 0 && slice.Picture.FieldMacroblock[macroblock.AddressB] ? 1 : 0);
        return Engine.DecodeDecision(FieldFlagBase + increment) != 0;
    }

    /// <inheritdoc/>
    internal override int ReadResidualBlock(H264FullSlice slice, int category, int plane, int x, int y, Span<int> levels)
    {
        levels.Clear();
        var hasFlag = !IsEightByEight(category) || slice.ChromaArrayType == Thrice;
        if (hasFlag && Engine.DecodeDecision(H264FullContextAdaptiveBinaryArithmeticCodingTables.CodedBlockFlag[category] + CodedBlockFlagIncrement(slice, category, plane, x, y)) == 0)
        {
            return 0;
        }

        var count = ReadSignificanceMap(slice, category, levels, slice.Macroblock.Field, out var lastPosition);
        ReadLevels(category, levels, lastPosition, count);
        return count;
    }

    /// <inheritdoc/>
    internal override void ReadPulseCodeModulationSamples(H264FullSlice slice)
    {
        var bits = new H264FullBits();
        bits.Start(Engine.Data, Engine.Length, Engine.BitPosition);
        bits.Align();
        var samples = slice.Macroblock.PulseCodeModulationSamples;
        var chromaSamples = Twice * slice.ChromaMacroblockWidth * slice.ChromaMacroblockHeight;
        for (var index = 0; index < H264FullMacroblock.PlaneSamples; index++)
        {
            samples[index] = (ushort)bits.ReadBits(slice.SequenceParameterSet.BitDepthLuma);
        }

        for (var index = 0; index < chromaSamples; index++)
        {
            samples[H264FullMacroblock.PlaneSamples + index] = (ushort)bits.ReadBits(slice.SequenceParameterSet.BitDepthChroma);
        }

        if (bits.IsOverrun)
        {
            throw new InvalidDataException("An H.264 slice is cut short.");
        }

        Engine.Restart(bits.Position);
    }

    /// <summary>Reads an Exp-Golomb suffix with bypass bins.</summary>
    /// <param name="order">The order of the code.</param>
    /// <returns>The value.</returns>
    /// <exception cref="InvalidDataException">The code is too long.</exception>
    internal int ReadExponentialGolomb(int order)
    {
        var sum = 0;
        var bits = order;
        while (Engine.DecodeBypass() != 0)
        {
            sum += 1 << bits;
            bits++;
            if (bits > MaxSuffixBits)
            {
                throw new InvalidDataException("An H.264 CABAC suffix is not valid.");
            }
        }

        for (var shift = bits - 1; shift >= 0; shift--)
        {
            sum += Engine.DecodeBypass() << shift;
        }

        return sum;
    }

    /// <summary>Reads the bins of a reference index after its first, which is 1: each further 1 adds one to the index.</summary>
    /// <returns>The index, at least 1.</returns>
    /// <exception cref="InvalidDataException">The index is too large.</exception>
    internal int ReadReferenceIndexTail()
    {
        var value = 1;
        var context = ReferenceIndexBase + Fourfold;
        while (Engine.DecodeDecision(context) != 0)
        {
            value++;
            context = ReferenceIndexBase + Fivefold;
            if (value > MaxReferenceIndex)
            {
                throw new InvalidDataException("An H.264 reference index is not valid.");
            }
        }

        return value;
    }

    /// <summary>Works out the context increment of the first bin of a motion vector difference from the sum of its neighbours' differences.</summary>
    /// <param name="sum">The sum of the absolute differences of the left and upper neighbours.</param>
    /// <returns>The increment, 0 to 2.</returns>
    private static int MotionIncrement(int sum)
    {
        if (sum < MotionNearSum)
        {
            return 0;
        }

        return sum > MotionFarSum ? Twice : 1;
    }

    /// <summary>Checks whether a block category holds 8x8 blocks.</summary>
    /// <param name="category">The block category.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsEightByEight(int category) => category is FirstEightByEight or FirstChromaPlaneEightByEight or SecondChromaPlaneEightByEight;

    /// <summary>Checks whether a block category holds the average levels of a block.</summary>
    /// <param name="category">The block category.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsAverage(int category) => category is H264FullCategory.LumaAverage or H264FullCategory.ChromaAverage or FirstChromaPlaneAverage or SecondChromaPlaneAverage;

    /// <summary>Finds the address of the macroblock next to the current one.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="x">The column of the luma location relative to the current macroblock.</param>
    /// <param name="y">The row of the luma location relative to the current macroblock.</param>
    /// <returns>The address, or -1 when it is not available.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int NeighbourAddress(H264FullSlice slice, int x, int y) =>
        H264FullNeighbours.Locate(slice, x, y, H264Picture.LumaSize, H264Picture.LumaSize).Address;

    /// <summary>Checks whether a neighbouring macroblock counts towards the context of intra_chroma_pred_mode.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="address">The neighbour's address, or -1.</param>
    /// <returns>Whether the neighbour is available, intra predicted and has a chroma mode other than 0.</returns>
    private static bool UsesChromaMode(H264FullSlice slice, int address) =>
        address >= 0 && slice.Picture.Kind[address] is not H264FullKind.PulseCodeModulation && slice.Picture.Kind[address].IsIntra() && slice.Picture.ChromaPredictionMode[address] != 0;

    /// <summary>Works out whether a neighbouring partition counts towards the context of ref_idx.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="list">The reference list.</param>
    /// <param name="location">The neighbouring location.</param>
    /// <returns>Whether the neighbour refers to a picture other than the first of its list.</returns>
    private static bool ReferenceIndexCondition(H264FullSlice slice, int list, H264FullLocation location)
    {
        if (!location.IsAvailable)
        {
            return false;
        }

        var picture = slice.Picture;
        var quarter = ((location.Y >> 3) << 1) + (location.X >> 3);
        if (((picture.DirectBlocks[location.Address] >> quarter) & 1) != 0)
        {
            return false;
        }

        var reference = picture.ReferenceIndices[list][(location.Address * H264FullPicture.QuartersPerMacroblock) + quarter];
        var scaled = slice.MacroblockAdaptiveFrameField && !slice.Macroblock.Field && picture.FieldMacroblock[location.Address];
        return reference > (scaled ? 1 : 0);
    }

    /// <summary>Gets the magnitude of the motion vector difference of a neighbouring partition, scaled between frame and field macroblocks.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="list">The reference list.</param>
    /// <param name="x">The column of the neighbouring luma sample.</param>
    /// <param name="y">The row of the neighbouring luma sample.</param>
    /// <param name="component">0 for horizontal, 1 for vertical.</param>
    /// <returns>The magnitude.</returns>
    private static int NeighbourDifference(H264FullSlice slice, int list, int x, int y, int component)
    {
        var location = H264FullNeighbours.Locate(slice, x, y, H264Picture.LumaSize, H264Picture.LumaSize);
        if (!location.IsAvailable)
        {
            return 0;
        }

        var block = ((location.Y >> 2) * Fourfold) + (location.X >> 2);
        var value = slice.Picture.VectorDifferences[list][(location.Address * H264FullPicture.VectorsPerMacroblock) + (block * Twice) + component];
        if (component == 0 || !slice.MacroblockAdaptiveFrameField)
        {
            return value;
        }

        var neighbourIsField = slice.Picture.FieldMacroblock[location.Address];
        if (neighbourIsField == slice.Macroblock.Field)
        {
            return value;
        }

        return neighbourIsField ? value * Twice : value / Twice;
    }

    /// <summary>Works out the context increment of a luma bin of the coded block pattern from one neighbouring 8x8 block.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="location">The neighbouring location.</param>
    /// <returns>1 when the neighbouring block carries no residual, otherwise 0.</returns>
    private static int PatternCondition(H264FullSlice slice, H264FullLocation location)
    {
        if (!location.IsAvailable || slice.Picture.Kind[location.Address] == H264FullKind.PulseCodeModulation)
        {
            return 0;
        }

        var quarter = ((location.Y >> 3) << 1) + (location.X >> 3);
        var coded = slice.Picture.Kind[location.Address] != H264FullKind.Skip && ((slice.Picture.CodedBlockPattern[location.Address] >> quarter) & 1) != 0;
        return coded ? 0 : 1;
    }

    /// <summary>Works out the context increment of a chroma bin of the coded block pattern from one neighbouring macroblock.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="address">The neighbour's address, or -1.</param>
    /// <param name="threshold">The chroma pattern value the neighbour has to reach.</param>
    /// <returns>1 when the neighbour carries chroma residual of at least that value.</returns>
    private static int ChromaPatternCondition(H264FullSlice slice, int address, int threshold)
    {
        if (address < 0)
        {
            return 0;
        }

        if (slice.Picture.Kind[address] == H264FullKind.PulseCodeModulation)
        {
            return 1;
        }

        return slice.Picture.Kind[address] != H264FullKind.Skip && (slice.Picture.CodedBlockPattern[address] >> 4) >= threshold ? 1 : 0;
    }

    /// <summary>Checks whether a macroblock kind is B_Skip or B_Direct_16x16, which count as predicted from neighbours in the context of mb_type.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>Whether the kind is a skipped or direct macroblock.</returns>
    private static bool IsDirectKind(H264FullKind kind) => kind is H264FullKind.Skip or H264FullKind.Direct16x16;

    /// <summary>Works out the context increment of coded_block_flag from the blocks to the left and above (clause 9.3.3.1.1.9).</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="category">The block category.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="x">The column of the block's first sample.</param>
    /// <param name="y">The row of the block's first sample.</param>
    /// <returns>The increment.</returns>
    private static int CodedBlockFlagIncrement(H264FullSlice slice, int category, int plane, int x, int y)
    {
        var isAverage = category is H264FullCategory.LumaAverage or H264FullCategory.ChromaAverage or FirstChromaPlaneAverage or SecondChromaPlaneAverage;
        var isChromaGrid = category == H264FullCategory.ChromaDetail;
        var width = isChromaGrid ? slice.ChromaMacroblockWidth : H264Picture.LumaSize;
        var height = isChromaGrid ? slice.ChromaMacroblockHeight : H264Picture.LumaSize;
        var left = isAverage ? H264FullNeighbours.Locate(slice, -1, 0, H264Picture.LumaSize, H264Picture.LumaSize) : H264FullNeighbours.Locate(slice, x - 1, y, width, height);
        var above = isAverage ? H264FullNeighbours.Locate(slice, 0, -1, H264Picture.LumaSize, H264Picture.LumaSize) : H264FullNeighbours.Locate(slice, x, y - 1, width, height);
        return FlagCondition(slice, category, plane, left, isChromaGrid) + (Twice * FlagCondition(slice, category, plane, above, isChromaGrid));
    }

    /// <summary>Works out the condition term of coded_block_flag for one neighbouring block.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="category">The block category.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="location">The neighbouring location.</param>
    /// <param name="isChromaGrid">Whether the blocks are chroma blocks of a grid 2 blocks wide.</param>
    /// <returns>The coded_block_flag of the neighbouring block, or what the rules put in its place.</returns>
    private static int FlagCondition(H264FullSlice slice, int category, int plane, H264FullLocation location, bool isChromaGrid)
    {
        if (!location.IsAvailable)
        {
            return slice.Macroblock.Kind.IsIntra() ? 1 : 0;
        }

        var picture = slice.Picture;
        if (picture.Kind[location.Address] == H264FullKind.PulseCodeModulation)
        {
            return 1;
        }

        if (IsAverage(category))
        {
            return (picture.AverageFlags[location.Address] >> plane) & 1;
        }

        if (IsEightByEight(category) && !picture.Transform8x8[location.Address])
        {
            return 0;
        }

        var first = (location.Address * H264FullPicture.CountsPerMacroblock) + (plane * H264FullPicture.BlocksPerMacroblock);
        var index = first + ((location.Y >> 2) * (isChromaGrid ? Twice : Fourfold)) + (location.X >> 2);
        return picture.CodedFlags[index];
    }

    /// <summary>Works out the context increment of the significance flag of a coefficient.</summary>
    /// <param name="category">The block category.</param>
    /// <param name="field">Whether the macroblock is a field macroblock.</param>
    /// <param name="position">The position of the coefficient in the scan.</param>
    /// <param name="chromaDivisor">How many positions share a context in blocks of chroma average levels.</param>
    /// <returns>The increment.</returns>
    private static int SignificantIncrement(int category, bool field, int position, int chromaDivisor)
    {
        if (IsEightByEight(category))
        {
            return (field ? H264FullContextAdaptiveBinaryArithmeticCodingTables.Significant8x8Field : H264FullContextAdaptiveBinaryArithmeticCodingTables.Significant8x8Frame)[position];
        }

        return category == H264FullCategory.ChromaAverage ? Math.Min(position / chromaDivisor, Twice) : position;
    }

    /// <summary>Works out the context increment of the first bin of the type of an intra macroblock from its neighbours.</summary>
    /// <param name="slice">The slice.</param>
    /// <returns>The increment, 0 to 2.</returns>
    private static int IntraTypeIncrement(H264FullSlice slice)
    {
        var left = NeighbourAddress(slice, -1, 0);
        var above = NeighbourAddress(slice, 0, -1);
        var leftCount = left >= 0 && !slice.Picture.Kind[left].HasBlockModes() ? 1 : 0;
        return leftCount + (above >= 0 && !slice.Picture.Kind[above].HasBlockModes() ? 1 : 0);
    }

    /// <summary>Reads the chroma part of the coded block pattern.</summary>
    /// <param name="slice">The slice.</param>
    /// <returns>0 for no chroma residual, 1 for average levels only, 2 for average and detail levels.</returns>
    private int ReadChromaPattern(H264FullSlice slice)
    {
        var left = NeighbourAddress(slice, -1, 0);
        var above = NeighbourAddress(slice, 0, -1);
        var increment = ChromaPatternCondition(slice, left, 1) + (Twice * ChromaPatternCondition(slice, above, 1));
        if (Engine.DecodeDecision(PatternChromaBase + increment) == 0)
        {
            return 0;
        }

        increment = ChromaPatternCondition(slice, left, Twice) + (Twice * ChromaPatternCondition(slice, above, Twice));
        return 1 + Engine.DecodeDecision(PatternChromaBase + Fourfold + increment);
    }

    /// <summary>Reads the type of an intra macroblock.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="contextBase">The first context of the type.</param>
    /// <param name="isIntraSlice">Whether the type is that of an I or SI slice, whose first bin has a context chosen by the neighbours.</param>
    /// <returns>The type, from 0 for I_NxN to 25 for I_PCM.</returns>
    private int ReadIntraType(H264FullSlice slice, int contextBase, bool isIntraSlice)
    {
        if (Engine.DecodeDecision(contextBase + (isIntraSlice ? IntraTypeIncrement(slice) : 0)) == 0)
        {
            return 0;
        }

        if (Engine.DecodeTerminate() != 0)
        {
            return IntraPulseCodeModulationType;
        }

        var offset = isIntraSlice ? Twice : 0;
        var intraSlice = isIntraSlice ? 1 : 0;
        var states = contextBase + offset;
        var type = 1 + (LumaCodedOffset * Engine.DecodeDecision(states + 1));
        if (Engine.DecodeDecision(states + Twice) != 0)
        {
            type += ChromaCodedOffset + (ChromaCodedOffset * Engine.DecodeDecision(states + Twice + intraSlice));
        }

        type += Twice * Engine.DecodeDecision(states + Thrice + intraSlice);
        return type + Engine.DecodeDecision(states + Thrice + (Twice * intraSlice));
    }

    /// <summary>Reads the type of a macroblock of a P slice.</summary>
    /// <param name="slice">The slice.</param>
    /// <returns>The type: 0 to 3 for the inter types, from 5 for the intra types.</returns>
    private int ReadPredictedType(H264FullSlice slice)
    {
        if (Engine.DecodeDecision(PredictedTypeBase) != 0)
        {
            return PredictedIntraOffset + ReadIntraType(slice, PredictedIntraBase, false);
        }

        if (Engine.DecodeDecision(PredictedTypeBase + 1) == 0)
        {
            return Engine.DecodeDecision(PredictedTypeBase + Twice) != 0 ? Thrice : 0;
        }

        return Engine.DecodeDecision(PredictedTypeBase + Thrice) != 0 ? 1 : Twice;
    }

    /// <summary>Reads the type of a macroblock of a B slice.</summary>
    /// <param name="slice">The slice.</param>
    /// <returns>The type: 0 to 22 for the inter types, from 23 for the intra types.</returns>
    private int ReadBidirectionalType(H264FullSlice slice)
    {
        var left = NeighbourAddress(slice, -1, 0);
        var above = NeighbourAddress(slice, 0, -1);
        var increment = (left >= 0 && !IsDirectKind(slice.Picture.Kind[left]) ? 1 : 0) + (above >= 0 && !IsDirectKind(slice.Picture.Kind[above]) ? 1 : 0);
        if (Engine.DecodeDecision(BidirectionalTypeBase + increment) == 0)
        {
            return 0;
        }

        if (Engine.DecodeDecision(BidirectionalTypeBase + Thrice) == 0)
        {
            return 1 + Engine.DecodeDecision(BidirectionalTypeBase + Fivefold);
        }

        var bits = Engine.DecodeDecision(BidirectionalTypeBase + Fourfold) << 3;
        bits |= Engine.DecodeDecision(BidirectionalTypeBase + Fivefold) << 2;
        bits |= Engine.DecodeDecision(BidirectionalTypeBase + Fivefold) << 1;
        bits |= Engine.DecodeDecision(BidirectionalTypeBase + Fivefold);
        return bits < BidirectionalShortBits ? bits + FirstBidirectionalPair : ReadLongBidirectionalType(slice, bits);
    }

    /// <summary>Reads the type of a macroblock of a B slice that needs a fifth bin.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="bits">The four bins read so far.</param>
    /// <returns>The type.</returns>
    private int ReadLongBidirectionalType(H264FullSlice slice, int bits) => bits switch
    {
        BidirectionalIntraBits => H264BTypes.IntraOffset + ReadIntraType(slice, BidirectionalIntraBase, false),
        BidirectionalLastPairBits => LastPairedType,
        BidirectionalPartitionsBits => H264BTypes.Partitions8x8,
        _ => ((bits << 1) | Engine.DecodeDecision(BidirectionalTypeBase + Fivefold)) - BidirectionalPairShift,
    };

    /// <summary>Reads the type of a sub-macroblock of a B slice.</summary>
    /// <returns>The type, from 0 for B_Direct_8x8 to 12.</returns>
    private int ReadBidirectionalSubType()
    {
        if (Engine.DecodeDecision(BidirectionalSubTypeBase) == 0)
        {
            return 0;
        }

        if (Engine.DecodeDecision(BidirectionalSubTypeBase + 1) == 0)
        {
            return 1 + Engine.DecodeDecision(BidirectionalSubTypeBase + Thrice);
        }

        var type = SubTypeFirstGroup;
        if (Engine.DecodeDecision(BidirectionalSubTypeBase + Twice) != 0)
        {
            if (Engine.DecodeDecision(BidirectionalSubTypeBase + Thrice) != 0)
            {
                return SubTypeLastGroup + Engine.DecodeDecision(BidirectionalSubTypeBase + Thrice);
            }

            type += SubTypeSecondGroupOffset;
        }

        type += Twice * Engine.DecodeDecision(BidirectionalSubTypeBase + Thrice);
        return type + Engine.DecodeDecision(BidirectionalSubTypeBase + Thrice);
    }

    /// <summary>Reads the significance map of a block and the positions it names.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="category">The block category.</param>
    /// <param name="levels">Receives a 1 at each significant position, which the levels replace.</param>
    /// <param name="field">Whether the macroblock is a field macroblock.</param>
    /// <param name="lastPosition">Receives the position of the last significant coefficient.</param>
    /// <returns>The number of significant coefficients.</returns>
    private int ReadSignificanceMap(H264FullSlice slice, int category, Span<int> levels, bool field, out int lastPosition)
    {
        var significantBase = (field ? H264FullContextAdaptiveBinaryArithmeticCodingTables.SignificantField : H264FullContextAdaptiveBinaryArithmeticCodingTables.SignificantFrame)[category];
        var lastBase = (field ? H264FullContextAdaptiveBinaryArithmeticCodingTables.LastField : H264FullContextAdaptiveBinaryArithmeticCodingTables.LastFrame)[category];
        var coefficientCount = levels.Length;
        var chromaDivisor = slice.ChromaArrayType == Twice ? Twice : 1;
        var count = 0;
        lastPosition = coefficientCount - 1;
        for (var position = 0; position < coefficientCount - 1; position++)
        {
            var significantIncrement = SignificantIncrement(category, field, position, chromaDivisor);
            if (Engine.DecodeDecision(significantBase + significantIncrement) == 0)
            {
                continue;
            }

            levels[position] = 1;
            count++;
            var lastIncrement = IsEightByEight(category) ? H264FullContextAdaptiveBinaryArithmeticCodingTables.Last8x8[position] : significantIncrement;
            if (Engine.DecodeDecision(lastBase + lastIncrement) == 0)
            {
                continue;
            }

            lastPosition = position;
            return count;
        }

        levels[coefficientCount - 1] = 1;
        return count + 1;
    }

    /// <summary>Reads the magnitude of a level that is greater than 1.</summary>
    /// <param name="context">The context of the prefix bins after the first.</param>
    /// <returns>The magnitude.</returns>
    private int ReadLargeMagnitude(int context)
    {
        const int prefixEnd = LevelPrefixLimit + 1;
        var magnitude = Twice;
        while (magnitude < prefixEnd && Engine.DecodeDecision(context) != 0)
        {
            magnitude++;
        }

        return magnitude == prefixEnd ? magnitude + ReadExponentialGolomb(0) : magnitude;
    }

    /// <summary>Reads the levels of the significant coefficients of a block, highest frequency first.</summary>
    /// <param name="category">The block category.</param>
    /// <param name="levels">Holds a 1 at each significant position; receives the levels.</param>
    /// <param name="lastPosition">The position of the last significant coefficient.</param>
    /// <param name="count">The number of significant coefficients.</param>
    private void ReadLevels(int category, Span<int> levels, int lastPosition, int count)
    {
        var baseContext = H264FullContextAdaptiveBinaryArithmeticCodingTables.AbsoluteLevel[category];
        var equalToOne = 0;
        var greaterThanOne = 0;
        var remaining = count;
        for (var position = lastPosition; position >= 0 && remaining > 0; position--)
        {
            if (levels[position] == 0)
            {
                continue;
            }

            remaining--;
            var first = baseContext + (greaterThanOne != 0 ? 0 : Math.Min(Fourfold, 1 + equalToOne));
            var magnitude = 1;
            if (Engine.DecodeDecision(first) != 0)
            {
                magnitude = ReadLargeMagnitude(baseContext + Fivefold + Math.Min(Fourfold - (category == H264FullCategory.ChromaAverage ? 1 : 0), greaterThanOne));
                greaterThanOne++;
            }
            else
            {
                equalToOne++;
            }

            levels[position] = Engine.DecodeBypass() != 0 ? -magnitude : magnitude;
        }
    }
}
