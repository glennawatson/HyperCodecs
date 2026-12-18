// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>Builds the merging candidate list of a prediction block and picks a candidate from it (8.5.3.2.2 to 8.5.3.2.5).</summary>
internal static class H265MergeCandidates
{
    /// <summary>The most candidates the list can hold.</summary>
    private const int MaximumCandidates = 6;

    /// <summary>The number of spatial candidates.</summary>
    private const int SpatialCandidates = 4;

    /// <summary>The prediction block width plus height that forbids bi-prediction.</summary>
    private const int NoBidirectionalSize = 12;

    /// <summary>The coding unit size above which merge levels may be shared across its prediction blocks.</summary>
    private const int SharedListUnitSize = 8;

    /// <summary>The first merge level that shares candidate lists.</summary>
    private const int SharedLevel = 2;

    /// <summary>Gets the first list index of the pair used to build each combined candidate (Table 8-7).</summary>
    private static ReadOnlySpan<byte> CombinedFirst => [0x00, 0x01, 0x00, 0x02, 0x01, 0x02, 0x00, 0x03, 0x01, 0x03, 0x02, 0x03];

    /// <summary>Gets the second list index of the pair used to build each combined candidate (Table 8-7).</summary>
    private static ReadOnlySpan<byte> CombinedSecond => [0x01, 0x00, 0x02, 0x00, 0x02, 0x01, 0x03, 0x00, 0x03, 0x01, 0x03, 0x02];

    /// <summary>Derives the motion of a prediction block coded in merge mode.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="block">The prediction block.</param>
    /// <param name="mergeIndex">The merge_idx.</param>
    /// <returns>The motion.</returns>
    internal static H265PredictionUnitMotion Derive(H265SliceContext context, in H265PredictionUnitBlock block, int mergeIndex)
    {
        var original = block.Area;
        var shared = block;
        if (context.PictureParameterSet.Log2ParallelMergeLevel > SharedLevel && block.UnitSize == SharedListUnitSize)
        {
            shared = new(block.Unit with { PartMode = H265PartMode.Part2Nx2N }, new(block.Unit.X, block.Unit.Y, SharedListUnitSize, SharedListUnitSize), 0);
        }

        Span<H265PredictionUnitMotion> list = stackalloc H265PredictionUnitMotion[MaximumCandidates];
        var count = BuildSpatial(context, shared, list);
        if (count <= mergeIndex)
        {
            count = AddTemporal(context, shared, list, count);
        }

        if (count <= mergeIndex && context.Header.SliceType == H265SliceType.B)
        {
            count = AddCombined(context, list, count);
        }

        if (count <= mergeIndex)
        {
            count = AddZero(context, list, count, mergeIndex);
        }

        var motion = list[mergeIndex];
        if (motion.UsesList0 && motion.UsesList1 && original.Width + original.Height == NoBidirectionalSize)
        {
            motion = motion with { ReferenceIndex1 = -1, Vector1 = default };
        }

        return motion;
    }

    /// <summary>Makes the temporal candidate from what the co-located picture gives for each list.</summary>
    /// <param name="useL0">Whether list 0 gives a vector.</param>
    /// <param name="vector0">The list 0 vector.</param>
    /// <param name="useL1">Whether list 1 gives a vector.</param>
    /// <param name="vector1">The list 1 vector.</param>
    /// <returns>The candidate, which refers to the first picture of each list it uses.</returns>
    internal static H265PredictionUnitMotion TemporalCandidate(bool useL0, MotionVector vector0, bool useL1, MotionVector vector1) =>
        new(useL0 ? vector0 : default, useL1 ? vector1 : default, (sbyte)(useL0 ? 0 : -1), (sbyte)(useL1 ? 0 : -1));

    /// <summary>Tells whether two candidates make a combined bi-predictive candidate: the first predicts from list 0, the second from list 1, and they differ in picture or vector.</summary>
    /// <param name="first">The candidate that gives the list 0 part.</param>
    /// <param name="second">The candidate that gives the list 1 part.</param>
    /// <param name="list0">The pictures of list 0.</param>
    /// <param name="list1">The pictures of list 1.</param>
    /// <returns><see langword="true"/> when the candidates combine.</returns>
    internal static bool CanCombine(H265PredictionUnitMotion first, H265PredictionUnitMotion second, List<H265Picture> list0, List<H265Picture> list1) =>
        first.UsesList0 && second.UsesList1
        && (list0[first.ReferenceIndex0].PictureOrderCount != list1[second.ReferenceIndex1].PictureOrderCount || first.Vector0 != second.Vector1);

    /// <summary>Adds the spatial candidates in the order A1, B1, B0, A0, B2.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="block">The prediction block, or the coding unit's single block when the list is shared.</param>
    /// <param name="list">The candidate list.</param>
    /// <returns>The number of candidates.</returns>
    private static int BuildSpatial(H265SliceContext context, in H265PredictionUnitBlock block, Span<H265PredictionUnitMotion> list)
    {
        var area = block.Area;
        var leftNeighbour = Neighbour(context, block, area.X - 1, area.Y + area.Height - 1, SecondOfVerticalSplit(block));
        var aboveNeighbour = Neighbour(context, block, area.X + area.Width - 1, area.Y - 1, SecondOfHorizontalSplit(block));
        var aboveRightNeighbour = Neighbour(context, block, area.X + area.Width, area.Y - 1, false);
        var belowLeftNeighbour = Neighbour(context, block, area.X - 1, area.Y + area.Height, false);
        var count = leftNeighbour.Available ? Append(list, 0, leftNeighbour.Motion) : 0;
        count = aboveNeighbour.IsNew(leftNeighbour, default) ? Append(list, count, aboveNeighbour.Motion) : count;
        count = aboveRightNeighbour.IsNew(aboveNeighbour, default) ? Append(list, count, aboveRightNeighbour.Motion) : count;
        count = belowLeftNeighbour.IsNew(leftNeighbour, default) ? Append(list, count, belowLeftNeighbour.Motion) : count;
        if (count == SpatialCandidates)
        {
            return count;
        }

        var aboveLeftNeighbour = Neighbour(context, block, area.X - 1, area.Y - 1, false);
        return aboveLeftNeighbour.IsNew(leftNeighbour, aboveNeighbour) ? Append(list, count, aboveLeftNeighbour.Motion) : count;
    }

    /// <summary>Tells whether a block is the second of a split into a left and a right part, which may not merge with the first.</summary>
    /// <param name="block">The prediction block.</param>
    /// <returns><see langword="true"/> when the left neighbour is excluded.</returns>
    private static bool SecondOfVerticalSplit(in H265PredictionUnitBlock block) =>
        block.PartIndex == 1 && block.Unit.PartMode is H265PartMode.PartNx2N or H265PartMode.PartnLx2N or H265PartMode.PartnRx2N;

    /// <summary>Tells whether a block is the second of a split into an upper and a lower part, which may not merge with the first.</summary>
    /// <param name="block">The prediction block.</param>
    /// <returns><see langword="true"/> when the upper neighbour is excluded.</returns>
    private static bool SecondOfHorizontalSplit(in H265PredictionUnitBlock block) =>
        block.PartIndex == 1 && block.Unit.PartMode is H265PartMode.Part2NxN or H265PartMode.Part2NxnU or H265PartMode.Part2NxnD;

    /// <summary>Puts a candidate at the end of the list.</summary>
    /// <param name="list">The candidate list.</param>
    /// <param name="count">The candidates in the list.</param>
    /// <param name="motion">The candidate.</param>
    /// <returns>The new number of candidates.</returns>
    private static int Append(Span<H265PredictionUnitMotion> list, int count, H265PredictionUnitMotion motion)
    {
        list[count] = motion;
        return count + 1;
    }

    /// <summary>Finds a spatial neighbour that may supply a merge candidate: it must be available and outside the parallel merge region of the block.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="block">The prediction block.</param>
    /// <param name="neighbourX">The neighbour's column.</param>
    /// <param name="neighbourY">The neighbour's row.</param>
    /// <param name="excluded">Whether the split of the coding unit rules the neighbour out.</param>
    /// <returns>The neighbour.</returns>
    private static H265MergeNeighbour Neighbour(H265SliceContext context, in H265PredictionUnitBlock block, int neighbourX, int neighbourY, bool excluded)
    {
        var area = block.Area;
        var level = context.PictureParameterSet.Log2ParallelMergeLevel;
        var inSameRegion = area.X >> level == neighbourX >> level && area.Y >> level == neighbourY >> level;
        var usable = !excluded && !inSameRegion && H265PredictionUnitAvailability.IsAvailable(context, block, neighbourX, neighbourY);
        return new(usable, usable ? context.Picture.Motion[context.Picture.GridIndex(neighbourX, neighbourY)] : H265PredictionUnitMotion.None);
    }

    /// <summary>Adds the temporal candidate.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="block">The prediction block.</param>
    /// <param name="list">The candidate list.</param>
    /// <param name="count">The candidates in the list.</param>
    /// <returns>The new number of candidates.</returns>
    private static int AddTemporal(H265SliceContext context, in H265PredictionUnitBlock block, Span<H265PredictionUnitMotion> list, int count)
    {
        var useL0 = H265TemporalMotion.TryGet(context, block.Area, 0, 0, out var vector0);
        var useL1 = false;
        var vector1 = default(MotionVector);
        if (context.Header.SliceType == H265SliceType.B)
        {
            useL1 = H265TemporalMotion.TryGet(context, block.Area, 1, 0, out vector1);
        }

        if (!useL0 && !useL1)
        {
            return count;
        }

        list[count] = TemporalCandidate(useL0, vector0, useL1, vector1);
        return count + 1;
    }

    /// <summary>Adds combined bi-predictive candidates built from pairs of the candidates so far (8.5.3.2.4).</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="list">The candidate list.</param>
    /// <param name="count">The candidates in the list.</param>
    /// <returns>The new number of candidates.</returns>
    private static int AddCombined(H265SliceContext context, Span<H265PredictionUnitMotion> list, int count)
    {
        var original = count;
        var maximumCandidates = context.Header.References.MaximumMergeCandidate;
        if (original <= 1 || original >= maximumCandidates)
        {
            return count;
        }

        for (var combIndex = 0; combIndex < original * (original - 1); combIndex++)
        {
            var first = list[CombinedFirst[combIndex]];
            var second = list[CombinedSecond[combIndex]];
            if (CanCombine(first, second, context.ReferenceList0, context.ReferenceList1))
            {
                count = Append(list, count, new(first.Vector0, second.Vector1, first.ReferenceIndex0, second.ReferenceIndex1));
            }

            if (count == maximumCandidates)
            {
                break;
            }
        }

        return count;
    }

    /// <summary>Adds zero motion candidates until the list is long enough (8.5.3.2.5).</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="list">The candidate list.</param>
    /// <param name="count">The candidates in the list.</param>
    /// <param name="mergeIndex">The index of the candidate wanted.</param>
    /// <returns>The new number of candidates.</returns>
    private static int AddZero(H265SliceContext context, Span<H265PredictionUnitMotion> list, int count, int mergeIndex)
    {
        var references = context.Header.References;
        var isB = context.Header.SliceType == H265SliceType.B;
        var numberReferenceIndex = isB ? Math.Min(references.NumberReferenceIndexL0, references.NumberReferenceIndexL1) : references.NumberReferenceIndexL0;
        var zeroIndex = 0;
        while (count <= mergeIndex)
        {
            var referenceIndex = (sbyte)(zeroIndex < numberReferenceIndex ? zeroIndex : 0);
            count = Append(list, count, new(default, default, referenceIndex, isB ? referenceIndex : (sbyte)-1));
            zeroIndex++;
        }

        return count;
    }
}
