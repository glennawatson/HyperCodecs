// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.H265;

/// <summary>Reads the weighted prediction parameters of a slice, pred_weight_table() (7.3.6.3 and 7.4.7.3).</summary>
internal static class H265PredictionWeightReader
{
    /// <summary>The largest base 2 logarithm of a weight denominator.</summary>
    private const int MaximumDenominator = 7;

    /// <summary>The half range of an offset when high precision offsets are off.</summary>
    private const int StandardHalfRangeBits = 7;

    /// <summary>The two chroma components.</summary>
    private const int ChromaComponents = 2;

    /// <summary>Reads the table.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="listSizes">The pictures in list 0 and list 1; the second is 0 in a P slice.</param>
    /// <param name="weights">Receives the weights; what it held is replaced.</param>
    /// <exception cref="InvalidDataException">A denominator is out of range.</exception>
    internal static void Read(ref MostSignificantBitReader reader, H265SequenceParameterSet sequenceParameterSet, ReferenceListCounts listSizes, H265PredictionWeights weights)
    {
        var lumaDenominator = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var hasChroma = sequenceParameterSet.ChromaArrayType != ChromaSampling.Monochrome;
        var chromaDenominator = hasChroma ? lumaDenominator + ExponentialGolomb.ReadSigned(ref reader) : lumaDenominator;
        if (lumaDenominator is < 0 or > MaximumDenominator || chromaDenominator is < 0 or > MaximumDenominator)
        {
            throw new InvalidDataException("A weighted prediction denominator is out of range.");
        }

        var halves = new LumaChroma(HalfRange(sequenceParameterSet, sequenceParameterSet.BitDepthLuma), HalfRange(sequenceParameterSet, sequenceParameterSet.BitDepthChroma));
        var denominators = new LumaChroma(lumaDenominator, chromaDenominator);
        weights.LumaLog2Denominator = lumaDenominator;
        weights.ChromaLog2Denominator = chromaDenominator;
        ReadList(ref reader, listSizes.L0, hasChroma, denominators, halves, weights.List0);
        weights.HasList1 = listSizes.L1 > 0;
        if (weights.HasList1)
        {
            ReadList(ref reader, listSizes.L1, hasChroma, denominators, halves, weights.List1Storage);
        }
    }

    /// <summary>Gets the half range of the offsets (the WpOffsetHalfRange variables).</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="bitDepth">The bit depth of the component.</param>
    /// <returns>The half range.</returns>
    private static int HalfRange(H265SequenceParameterSet sequenceParameterSet, int bitDepth) => 1 << (sequenceParameterSet.Range.HighPrecisionOffsets ? bitDepth - 1 : StandardHalfRangeBits);

    /// <summary>Reads the weights of one list.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="count">The pictures in the list.</param>
    /// <param name="hasChroma">Whether chroma weights are present.</param>
    /// <param name="denominators">The weight denominators.</param>
    /// <param name="halves">The half ranges of the offsets.</param>
    /// <param name="list">Receives the weights.</param>
    private static void ReadList(ref MostSignificantBitReader reader, int count, bool hasChroma, LumaChroma denominators, LumaChroma halves, H265WeightList list)
    {
        Span<bool> lumaFlags = stackalloc bool[H265WeightList.MaximumPictures];
        Span<bool> chromaFlags = stackalloc bool[H265WeightList.MaximumPictures];
        chromaFlags.Clear();
        for (var index = 0; index < count; index++)
        {
            lumaFlags[index] = reader.ReadBit();
        }

        if (hasChroma)
        {
            for (var outerIndex = 0; outerIndex < count; outerIndex++)
            {
                chromaFlags[outerIndex] = reader.ReadBit();
            }
        }

        list.Begin(count);
        for (var loopIndex = 0; loopIndex < count; loopIndex++)
        {
            list.LumaWeight[loopIndex] = 1 << denominators.Luma;
            if (lumaFlags[loopIndex])
            {
                list.LumaWeight[loopIndex] += ExponentialGolomb.ReadSigned(ref reader);
                list.LumaOffset[loopIndex] = ExponentialGolomb.ReadSigned(ref reader);
            }

            ReadChroma(ref reader, chromaFlags[loopIndex], loopIndex * ChromaComponents, denominators.Chroma, halves.Chroma, list.ChromaWeight, list.ChromaOffset);
        }
    }

    /// <summary>Reads the chroma weights of one picture (7-58).</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="present">Whether the picture has chroma weights.</param>
    /// <param name="first">The index of the picture's Cb entry.</param>
    /// <param name="denominator">The base 2 logarithm of the chroma denominator.</param>
    /// <param name="half">The half range of the chroma offsets.</param>
    /// <param name="weights">Receives the weights.</param>
    /// <param name="offsets">Receives the offsets.</param>
    private static void ReadChroma(ref MostSignificantBitReader reader, bool present, int first, int denominator, int half, int[] weights, int[] offsets)
    {
        for (var innerIndex = 0; innerIndex < ChromaComponents; innerIndex++)
        {
            weights[first + innerIndex] = 1 << denominator;
            if (!present)
            {
                continue;
            }

            weights[first + innerIndex] += ExponentialGolomb.ReadSigned(ref reader);
            var delta = ExponentialGolomb.ReadSigned(ref reader);
            offsets[first + innerIndex] = Math.Clamp(half + delta - ((half * weights[first + innerIndex]) >> denominator), -half, half - 1);
        }
    }
}
