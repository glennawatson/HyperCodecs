// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.H265;

/// <summary>Filters one segment of a block edge: four samples along the edge for luma, fewer for subsampled chroma (8.7.2.5.3 to 8.7.2.5.8).</summary>
internal static class H265EdgeFilter
{
    /// <summary>The samples along a luma edge segment.</summary>
    private const int LumaSegment = 4;

    /// <summary>The last sample along a luma edge segment.</summary>
    private const int LastLumaSample = LumaSegment - 1;

    /// <summary>The bit depth the thresholds in the tables are given for.</summary>
    private const int BaseBitDepth = 8;

    /// <summary>The offset a luma quantiser index gets for a strength of 2 or more.</summary>
    private const int StrengthStep = 2;

    /// <summary>The factor of the tc threshold on the flatness test.</summary>
    private const int FlatFactor = 5;

    /// <summary>The factor of tc that the weak filter's change must stay below.</summary>
    private const int WeakFactor = 10;

    /// <summary>The offset a chroma edge adds to its quantiser index.</summary>
    private const int ChromaStrength = 2;

    /// <summary>The shift of beta that the bend of a row must stay below for the strong filter.</summary>
    private const int BendShift = 2;

    /// <summary>The shift of beta that the step across the samples on each side must stay below for the strong filter.</summary>
    private const int StepShift = 3;

    /// <summary>The shift that turns beta into the limit for filtering the second samples.</summary>
    private const int SecondLimitShift = 3;

    /// <summary>The distance of the fourth sample from the edge.</summary>
    private const int FourthSample = 4;

    /// <summary>The rounding added to a sum of eight weights before it is shifted.</summary>
    private const int EighthRound = 4;

    /// <summary>The shift of a sum of eight weights.</summary>
    private const int EighthShift = 3;

    /// <summary>The rounding added to a sum of four weights before it is shifted.</summary>
    private const int QuarterRound = 2;

    /// <summary>The shift of a sum of four weights.</summary>
    private const int QuarterShift = 2;

    /// <summary>The weight of the nearest sample in the weak filter's step.</summary>
    private const int NearWeight = 9;

    /// <summary>The weight of the second sample in the weak filter's step.</summary>
    private const int FarWeight = 3;

    /// <summary>The rounding of the weak filter's step.</summary>
    private const int WeakRound = 8;

    /// <summary>The shift of the weak filter's step.</summary>
    private const int WeakShift = 4;

    /// <summary>The rounding of the chroma filter's step.</summary>
    private const int ChromaRound = 4;

    /// <summary>The shift of the chroma filter's step.</summary>
    private const int ChromaShift = 3;

    /// <summary>The weight of the nearest sample in the chroma filter's step: the shift that multiplies a difference by four.</summary>
    private const int ChromaNearShift = 2;

    /// <summary>The weight of the third sample in the strong filter.</summary>
    private const int ThirdWeight = 3;

    /// <summary>Filters a luma edge segment of four rows or columns.</summary>
    /// <param name="segment">Where the segment is.</param>
    /// <param name="parameters">The settings.</param>
    internal static void FilterLuma(H265EdgeSegment segment, in H265EdgeParameters parameters)
    {
        var scale = 1 << (parameters.BitDepth - BaseBitDepth);
        var beta = H265DeblockTables.BetaOf(Math.Clamp(parameters.QuantiserAverage + (parameters.BetaOffsetDividedBy2 << 1), 0, H265DeblockTables.MaximumBetaIndex)) * scale;
        var thresholdIndex = parameters.QuantiserAverage + (StrengthStep * (parameters.Strength - 1)) + (parameters.ClippingThresholdOffsetDividedBy2 << 1);
        var clippingThreshold = H265DeblockTables.ClippingThresholdOf(Math.Clamp(thresholdIndex, 0, H265DeblockTables.MaximumClippingThresholdIndex)) * scale;
        var plane = segment.Plane;
        var across = segment.Across;
        var followingIndex = segment.FollowingIndex;
        var last = followingIndex + (LastLumaSample * segment.Along);
        var precedingBend0 = SecondDifference(plane, followingIndex - across, -across);
        var precedingBend3 = SecondDifference(plane, last - across, -across);
        var followingBend0 = SecondDifference(plane, followingIndex, across);
        var followingBend3 = SecondDifference(plane, last, across);
        var combinedBend0 = precedingBend0 + followingBend0;
        var combinedBend3 = precedingBend3 + followingBend3;
        if (combinedBend0 + combinedBend3 >= beta)
        {
            return;
        }

        var strong = IsFlat(plane, followingIndex, across, combinedBend0 << 1, beta, clippingThreshold) && IsFlat(plane, last, across, combinedBend3 << 1, beta, clippingThreshold);
        var limit = (beta + (beta >> 1)) >> SecondLimitShift;
        var limits = new H265WeakLimits(clippingThreshold, precedingBend0 + precedingBend3 < limit, followingBend0 + followingBend3 < limit, (1 << parameters.BitDepth) - 1);
        for (var sampleIndex = 0; sampleIndex < LumaSegment; sampleIndex++)
        {
            var position = followingIndex + (sampleIndex * segment.Along);
            if (strong)
            {
                StrongFilter(plane, position, across, clippingThreshold, parameters);
                continue;
            }

            WeakFilter(plane, position, across, limits, parameters);
        }
    }

    /// <summary>Filters a chroma edge segment (8.7.2.5.5 and 8.7.2.5.8).</summary>
    /// <param name="segment">Where the segment is.</param>
    /// <param name="length">The samples along the segment.</param>
    /// <param name="parameters">The settings; the quantiser average is already mapped to the chroma quantiser.</param>
    internal static void FilterChroma(H265EdgeSegment segment, int length, in H265EdgeParameters parameters)
    {
        var scale = 1 << (parameters.BitDepth - BaseBitDepth);
        var thresholdIndex = parameters.QuantiserAverage + ChromaStrength + (parameters.ClippingThresholdOffsetDividedBy2 << 1);
        var clippingThreshold = H265DeblockTables.ClippingThresholdOf(Math.Clamp(thresholdIndex, 0, H265DeblockTables.MaximumClippingThresholdIndex)) * scale;
        var maximum = (1 << parameters.BitDepth) - 1;
        var plane = segment.Plane;
        var across = segment.Across;
        var secondAcross = across << 1;
        for (var sampleIndex = 0; sampleIndex < length; sampleIndex++)
        {
            var followingIndex = segment.FollowingIndex + (sampleIndex * segment.Along);
            var precedingSample0 = plane[followingIndex - across];
            var followingSample0 = plane[followingIndex];
            var delta = Math.Clamp(
                ((((followingSample0 - precedingSample0) << ChromaNearShift) + plane[followingIndex - secondAcross] - plane[followingIndex + across] + ChromaRound) >> ChromaShift),
                -clippingThreshold,
                clippingThreshold);
            if (!parameters.KeepPreceding)
            {
                plane[followingIndex - across] = (ushort)Math.Clamp(precedingSample0 + delta, 0, maximum);
            }

            if (!parameters.KeepFollowing)
            {
                plane[followingIndex] = (ushort)Math.Clamp(followingSample0 - delta, 0, maximum);
            }
        }
    }

    /// <summary>Measures how much the samples on one side of the edge bend: |s2 - 2 s1 + s0|.</summary>
    /// <param name="plane">The plane.</param>
    /// <param name="origin">The index of the sample nearest the edge on that side.</param>
    /// <param name="step">The distance from one sample to the next one further from the edge: negative for the P side.</param>
    /// <returns>The measure.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int SecondDifference(ushort[] plane, int origin, int step) =>
        Math.Abs(plane[origin + (step << 1)] - (plane[origin + step] << 1) + plane[origin]);

    /// <summary>Tells whether the samples near a row or column of the edge are flat enough for the strong filter (8.7.2.5.6).</summary>
    /// <param name="plane">The plane.</param>
    /// <param name="edgeSampleIndex">The index of the first Q sample of the row or column.</param>
    /// <param name="across">The distance between samples across the edge.</param>
    /// <param name="combinedCurvature">Twice the sum of the bends on both sides.</param>
    /// <param name="strengthThreshold">The strength threshold.</param>
    /// <param name="clippingThreshold">The clipping threshold.</param>
    /// <returns><see langword="true"/> when the row or column is flat.</returns>
    private static bool IsFlat(ushort[] plane, int edgeSampleIndex, int across, int combinedCurvature, int strengthThreshold, int clippingThreshold)
    {
        var precedingSample0 = plane[edgeSampleIndex - across];
        var precedingSample3 = plane[edgeSampleIndex - (FourthSample * across)];
        var followingSample0 = plane[edgeSampleIndex];
        var followingSample3 = plane[edgeSampleIndex + (LastLumaSample * across)];
        return combinedCurvature < (strengthThreshold >> BendShift)
            && Math.Abs(precedingSample3 - precedingSample0) + Math.Abs(followingSample0 - followingSample3) < (strengthThreshold >> StepShift)
            && Math.Abs(precedingSample0 - followingSample0) < (((FlatFactor * clippingThreshold) + 1) >> 1);
    }

    /// <summary>Applies the strong filter to one row or column of samples (8-389 to 8-394).</summary>
    /// <param name="plane">The plane.</param>
    /// <param name="edgeSampleIndex">The index of the first Q sample.</param>
    /// <param name="across">The distance between samples across the edge.</param>
    /// <param name="clippingThreshold">The clipping threshold.</param>
    /// <param name="parameters">The settings.</param>
    private static void StrongFilter(ushort[] plane, int edgeSampleIndex, int across, int clippingThreshold, in H265EdgeParameters parameters)
    {
        var second = across << 1;
        var third = second + across;
        int precedingSample0 = plane[edgeSampleIndex - across];
        int precedingSample1 = plane[edgeSampleIndex - second];
        int precedingSample2 = plane[edgeSampleIndex - third];
        int precedingSample3 = plane[edgeSampleIndex - (second << 1)];
        int followingSample0 = plane[edgeSampleIndex];
        int followingSample1 = plane[edgeSampleIndex + across];
        int followingSample2 = plane[edgeSampleIndex + second];
        int followingSample3 = plane[edgeSampleIndex + third];
        var range = clippingThreshold << 1;
        if (!parameters.KeepPreceding)
        {
            plane[edgeSampleIndex
                - across] = (ushort)Math.Clamp(
                    (precedingSample2 + (precedingSample1 << 1) + (precedingSample0 << 1) + (followingSample0 << 1) + followingSample1 + EighthRound) >> EighthShift,
                    precedingSample0 - range,
                    precedingSample0 + range);
            plane[edgeSampleIndex - second] = (ushort)Math.Clamp(
                (precedingSample2 + precedingSample1 + precedingSample0 + followingSample0 + QuarterRound) >> QuarterShift,
                precedingSample1 - range,
                precedingSample1 + range);
            plane[edgeSampleIndex
                - third] = (ushort)Math.Clamp(
                    ((precedingSample3 << 1) + (ThirdWeight * precedingSample2) + precedingSample1 + precedingSample0 + followingSample0 + EighthRound) >> EighthShift,
                    precedingSample2 - range,
                    precedingSample2 + range);
        }

        if (parameters.KeepFollowing)
        {
            return;
        }

        plane[edgeSampleIndex] = (ushort)Math.Clamp(
            (precedingSample1 + (precedingSample0 << 1) + (followingSample0 << 1) + (followingSample1 << 1) + followingSample2 + EighthRound) >> EighthShift,
            followingSample0 - range,
            followingSample0 + range);
        plane[edgeSampleIndex + across] = (ushort)Math.Clamp(
            (precedingSample0 + followingSample0 + followingSample1 + followingSample2 + QuarterRound) >> QuarterShift,
            followingSample1 - range,
            followingSample1 + range);
        plane[edgeSampleIndex
            + second] = (ushort)Math.Clamp(
                (precedingSample0 + followingSample0 + followingSample1 + (ThirdWeight * followingSample2) + (followingSample3 << 1) + EighthRound) >> EighthShift,
                followingSample2 - range,
                followingSample2 + range);
    }

    /// <summary>Applies the weak filter to one row or column of samples (8-395 to 8-402).</summary>
    /// <param name="plane">The plane.</param>
    /// <param name="edgeSampleIndex">The index of the first Q sample.</param>
    /// <param name="across">The distance between samples across the edge.</param>
    /// <param name="limits">The thresholds and which second samples may change.</param>
    /// <param name="parameters">The settings.</param>
    private static void WeakFilter(ushort[] plane, int edgeSampleIndex, int across, H265WeakLimits limits, in H265EdgeParameters parameters)
    {
        var second = across << 1;
        int precedingSample0 = plane[edgeSampleIndex - across];
        int precedingSample1 = plane[edgeSampleIndex - second];
        int precedingSample2 = plane[edgeSampleIndex - second - across];
        int followingSample0 = plane[edgeSampleIndex];
        int followingSample1 = plane[edgeSampleIndex + across];
        int followingSample2 = plane[edgeSampleIndex + second];
        var delta = ((NearWeight * (followingSample0 - precedingSample0)) - (FarWeight * (followingSample1 - precedingSample1)) + WeakRound) >> WeakShift;
        if (Math.Abs(delta) >= limits.ClippingThreshold * WeakFactor)
        {
            return;
        }

        var clippingThreshold = limits.ClippingThreshold;
        delta = Math.Clamp(delta, -clippingThreshold, clippingThreshold);
        var half = clippingThreshold >> 1;
        if (!parameters.KeepPreceding)
        {
            plane[edgeSampleIndex - across] = (ushort)Math.Clamp(precedingSample0 + delta, 0, limits.Maximum);
            if (limits.FilterPrecedingSecond)
            {
                var change = Math.Clamp((((precedingSample2 + precedingSample0 + 1) >> 1) - precedingSample1 + delta) >> 1, -half, half);
                plane[edgeSampleIndex - second] = (ushort)Math.Clamp(precedingSample1 + change, 0, limits.Maximum);
            }
        }

        if (parameters.KeepFollowing)
        {
            return;
        }

        plane[edgeSampleIndex] = (ushort)Math.Clamp(followingSample0 - delta, 0, limits.Maximum);
        if (limits.FilterFollowingSecond)
        {
            var change = Math.Clamp((((followingSample2 + followingSample0 + 1) >> 1) - followingSample1 - delta) >> 1, -half, half);
            plane[edgeSampleIndex + across] = (ushort)Math.Clamp(followingSample1 + change, 0, limits.Maximum);
        }
    }
}
