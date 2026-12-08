// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>Temporal luma motion vector prediction from the co-located picture (8.5.3.2.8 and 8.5.3.2.9).</summary>
internal static class H265TemporalMotion
{
    /// <summary>The base 2 logarithm of the grid on which the co-located motion is kept.</summary>
    private const int ColocatedLog2 = 4;

    /// <summary>Finds the temporal motion vector predictor of a prediction block for one reference picture.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="area">The prediction block.</param>
    /// <param name="list">The reference list, 0 or 1.</param>
    /// <param name="referenceIndex">The reference index in that list.</param>
    /// <param name="vector">Receives the predictor.</param>
    /// <returns><see langword="true"/> when a predictor is available.</returns>
    internal static bool TryGet(H265SliceContext context, BlockRect area, int list, int referenceIndex, out MotionVector vector)
    {
        vector = default;
        if (!context.Header.TemporalMotionVectorPredictor)
        {
            return false;
        }

        var references = context.Header.References;
        var colocatedPicture = (references.CollocatedFromL0 ? context.ReferenceList0 : context.ReferenceList1)[references.CollocatedReferenceIndex];
        var picture = context.Picture;
        var bottom = area.Y + area.Height;
        var right = area.X + area.Width;
        var codingTreeBlockLog2 = context.Layout.CodingTreeBlockLog2;
        if (area.Y >> codingTreeBlockLog2 == bottom >> codingTreeBlockLog2 && bottom < picture.Height && right < picture.Width
            && TryColocated(context, colocatedPicture, Align(right), Align(bottom), list, referenceIndex, out vector))
        {
            return true;
        }

        return TryColocated(context, colocatedPicture, Align(area.X + (area.Width >> 1)), Align(area.Y + (area.Height >> 1)), list, referenceIndex, out vector);
    }

    /// <summary>Picks which list of a bi-predicted co-located block supplies the vector.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="motion">The co-located motion.</param>
    /// <param name="list">The reference list of the current block.</param>
    /// <returns>0 or 1.</returns>
    internal static int ColocatedList(H265SliceContext context, H265PredictionUnitMotion motion, int list)
    {
        if (!motion.UsesList0)
        {
            return 1;
        }

        if (!motion.UsesList1)
        {
            return 0;
        }

        if (context.NoBackwardPrediction)
        {
            return list;
        }

        return context.Header.References.CollocatedFromL0 ? 1 : 0;
    }

    /// <summary>Rounds a luma position down to the 16x16 grid on which co-located motion is kept.</summary>
    /// <param name="position">The position.</param>
    /// <returns>The aligned position.</returns>
    private static int Align(int position) => (position >> ColocatedLog2) << ColocatedLog2;

    /// <summary>Derives the predictor from the motion at one position of the co-located picture (8.5.3.2.9).</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="colocatedPicture">The co-located picture.</param>
    /// <param name="column">The aligned column in the co-located picture.</param>
    /// <param name="row">The aligned row in the co-located picture.</param>
    /// <param name="list">The reference list of the current block.</param>
    /// <param name="referenceIndex">The reference index of the current block.</param>
    /// <param name="vector">Receives the predictor.</param>
    /// <returns><see langword="true"/> when the position yields a predictor.</returns>
    private static bool TryColocated(H265SliceContext context, H265Picture colocatedPicture, int column, int row, int list, int referenceIndex, out MotionVector vector)
    {
        vector = default;
        colocatedPicture.WaitForDecodedRow(row >> context.Layout.CodingTreeBlockLog2, context.Tokens);
        var index = colocatedPicture.GridIndex(column, row);
        if (colocatedPicture.Kind[index] != H265Picture.Inter)
        {
            return false;
        }

        var motion = colocatedPicture.Motion[index];
        var collocatedList = ColocatedList(context, motion, list);
        var collocatedVector = collocatedList == 0 ? motion.Vector0 : motion.Vector1;
        var collocatedReferenceIndex = collocatedList == 0 ? motion.ReferenceIndex0 : motion.ReferenceIndex1;
        var codingTreeBlock = ((row >> context.Layout.CodingTreeBlockLog2) * context.Layout.WidthInCodingTreeBlocks) + (column >> context.Layout.CodingTreeBlockLog2);
        var slice = colocatedPicture.SliceReferences[colocatedPicture.ReferencesIndexOfCodingTreeBlock[codingTreeBlock]];
        var collocatedReferencePictureOrderCount = collocatedList == 0 ? slice.PictureOrderCount0[collocatedReferenceIndex] : slice.PictureOrderCount1[collocatedReferenceIndex];
        var collocatedReferenceLong = collocatedList == 0 ? slice.LongTerm0[collocatedReferenceIndex] : slice.LongTerm1[collocatedReferenceIndex];
        var target = (list == 0 ? context.ReferenceList0 : context.ReferenceList1)[referenceIndex];
        var currentLong = context.IsLongTerm(list, referenceIndex);
        if (currentLong != collocatedReferenceLong)
        {
            return false;
        }

        var colocatedDistance = colocatedPicture.PictureOrderCount - collocatedReferencePictureOrderCount;
        var currentDifference = context.Picture.PictureOrderCount - target.PictureOrderCount;
        vector = currentLong || colocatedDistance == currentDifference ? collocatedVector : H265MotionScaling.Scale(collocatedVector, colocatedDistance, currentDifference);
        return true;
    }
}
