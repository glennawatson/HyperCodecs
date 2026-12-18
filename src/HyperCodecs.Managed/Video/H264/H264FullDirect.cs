// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.H264;

/// <summary>Derives the motion of direct predicted blocks in B slices (clause 8.4.1.2 of ITU-T H.264).</summary>
internal static class H264FullDirect
{
    /// <summary>The count two: a double weight, a doubling step, or a shift or distance of two.</summary>
    private const int Twice = 2;

    /// <summary>The count three: a triple weight, or a shift or distance of three.</summary>
    private const int Thrice = 3;

    /// <summary>The largest magnitude a motion vector component of a still co-located block can have.</summary>
    private const int StillLimit = 1;

    /// <summary>The number of fractional bits of the distance scale factor.</summary>
    private const int ScaleShift = 8;

    /// <summary>The rounding added to a scaled motion vector.</summary>
    private const int ScaleRounding = 128;

    /// <summary>The numerator of the inverse of the distance between pictures.</summary>
    private const int InverseNumerator = 16_384;

    /// <summary>The rounding of the distance scale factor.</summary>
    private const int FactorRounding = 32;

    /// <summary>The fractional bits of the inverse distance.</summary>
    private const int FactorShift = 6;

    /// <summary>The smallest distance scale factor.</summary>
    private const int FactorMinimum = -1024;

    /// <summary>The largest distance scale factor.</summary>
    private const int FactorMaximum = 1023;

    /// <summary>The smallest clipped picture distance.</summary>
    private const int DistanceMinimum = -128;

    /// <summary>The largest clipped picture distance.</summary>
    private const int DistanceMaximum = 127;

    /// <summary>The offset of the corner block of the macroblock's far column or row.</summary>
    private const int CornerOffset = 12;

    /// <summary>Derives the motion of 8x8 quarters of the current macroblock that are direct predicted, and stores it.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="quarters">The quarters to derive, as bits 0 to 3.</param>
    internal static void Derive(H264FullSlice slice, int quarters)
    {
        if (slice.Header.References.DirectSpatialMotionVectorPrediction)
        {
            DeriveSpatial(slice, quarters);
        }
        else
        {
            DeriveTemporal(slice, quarters);
        }
    }

    /// <summary>Gets the picture distance between two pictures, clipped as the scaling of motion vectors needs.</summary>
    /// <param name="first">The picture order count of the first picture.</param>
    /// <param name="second">The picture order count of the second picture.</param>
    /// <returns>The distance.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int ClippedDistance(int first, int second) => Math.Clamp(first - second, DistanceMinimum, DistanceMaximum);

    /// <summary>Works out the distance scale factor of motion vectors from the distances of two pictures.</summary>
    /// <param name="currentDistance">The clipped distance between the current picture and the first reference.</param>
    /// <param name="referenceDistance">The clipped distance between the two references.</param>
    /// <returns>The factor.</returns>
    internal static int ScaleFactor(int currentDistance, int referenceDistance)
    {
        var inverse = (InverseNumerator + Math.Abs(referenceDistance / Twice)) / referenceDistance;
        return Math.Clamp(((currentDistance * inverse) + FactorRounding) >> FactorShift, FactorMinimum, FactorMaximum);
    }

    /// <summary>Gets the lowest reference index of a list that is equal to the choice or holds a picture of a frame.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="frameUniqueIdentifier">The identity of the frame.</param>
    /// <param name="structure">The part of the frame the entry must be.</param>
    /// <returns>The index, or 0 when the list holds no such entry.</returns>
    private static int FindInList0(H264FullSlice slice, int frameUniqueIdentifier, int structure)
    {
        for (var index = 0; index < slice.ListSizes[0]; index++)
        {
            var entry = slice.Lists[0][index];
            if (entry.Frame is { } frame && frame.UniqueIdentifier == frameUniqueIdentifier && (int)entry.Structure == structure)
            {
                return index;
            }
        }

        return 0;
    }

    /// <summary>Finds the lowest index of list 0 for a picture the co-located block referred to (MapColToList0).</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="colocated">The co-located partition.</param>
    /// <returns>The reference index.</returns>
    private static int MapToList0(H264FullSlice slice, H264FullColocated colocated)
    {
        var frameUniqueIdentifier = colocated.ReferencePicture >> 2;
        var structure = colocated.ReferencePicture & Thrice;
        if (colocated.Scale == H264FullColocated.OneToOne)
        {
            if (!slice.FieldPicture && slice.Macroblock.Field)
            {
                var frameIndex = FindInList0(slice, frameUniqueIdentifier, (int)H264FullStructure.Frame);
                var same = structure == (slice.Macroblock.IsBottom ? (int)H264FullStructure.Bottom : (int)H264FullStructure.Top);
                return (frameIndex << 1) + (same ? 0 : 1);
            }

            return FindInList0(slice, frameUniqueIdentifier, structure);
        }

        if (colocated.Scale == H264FullColocated.FrameToField)
        {
            return slice.FieldPicture ? FindInList0(slice, frameUniqueIdentifier, (int)slice.Structure) : FindInList0(slice, frameUniqueIdentifier, (int)H264FullStructure.Frame) << 1;
        }

        return FindInList0(slice, frameUniqueIdentifier, (int)H264FullStructure.Frame);
    }

    /// <summary>Finds the position of the corner or own 4x4 block a block of a quarter takes its co-located motion from.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="quarter">The quarter.</param>
    /// <param name="subBlock">The 4x4 block inside the quarter, 0 to 3.</param>
    /// <param name="x">Receives the column of the location.</param>
    /// <param name="y">Receives the row of the location.</param>
    private static void ColocatedLocation(H264FullSlice slice, int quarter, int subBlock, out int x, out int y)
    {
        if (slice.SequenceParameterSet.Direct8x8Inference)
        {
            x = (quarter & 1) * CornerOffset;
            y = (quarter >> 1) * CornerOffset;
            return;
        }

        x = ((quarter & 1) << 3) + ((subBlock & 1) << 2);
        y = ((quarter >> 1) << 3) + ((subBlock >> 1) << 2);
    }

    /// <summary>Derives spatial direct prediction.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="quarters">The quarters to derive.</param>
    private static void DeriveSpatial(H264FullSlice slice, int quarters)
    {
        var choice = ChooseSpatial(slice);
        for (var quarter = 0; quarter < H264FullPicture.QuartersPerMacroblock; quarter++)
        {
            if (((quarters >> quarter) & 1) != 0)
            {
                DeriveSpatialQuarter(slice, quarter, choice);
            }
        }
    }

    /// <summary>Picks the reference indices and predicted vectors of spatial direct prediction.</summary>
    /// <param name="slice">The slice.</param>
    /// <returns>The choice.</returns>
    private static H264FullSpatialChoice ChooseSpatial(H264FullSlice slice)
    {
        var reference0 = SpatialReference(slice, 0);
        var reference1 = SpatialReference(slice, 1);
        var shortTerm = !slice.ReferenceOf(1, 0).LongTerm;
        return reference0 < 0 && reference1 < 0
            ? new(0, 0, default, shortTerm)
            : new(reference0, reference1, new(PredictSpatial(slice, 0, reference0), PredictSpatial(slice, 1, reference1)), shortTerm);
    }

    /// <summary>Derives spatial direct prediction for one quarter.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="quarter">The quarter.</param>
    /// <param name="choice">The reference indices and predicted vectors.</param>
    private static void DeriveSpatialQuarter(H264FullSlice slice, int quarter, H264FullSpatialChoice choice)
    {
        H264FullMotion.StoreReference(slice, 0, quarter, choice.First);
        H264FullMotion.StoreReference(slice, 1, quarter, choice.Second);
        for (var subBlock = 0; subBlock < H264FullPicture.QuartersPerMacroblock; subBlock++)
        {
            ColocatedLocation(slice, quarter, subBlock, out var colocatedX, out var colocatedY);
            var colocated = H264FullColocated.Find(slice, colocatedX, colocatedY);
            var still = choice.ShortTerm && colocated.Reference == 0 && Math.Abs(colocated.X) <= StillLimit && Math.Abs(colocated.Y) <= StillLimit;
            StoreVectors(slice, quarter, subBlock, still ? choice.WhenStill : choice.Predicted);
        }
    }

    /// <summary>Predicts the motion vector of spatial direct prediction for a list.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="list">The reference list.</param>
    /// <param name="reference">The reference index of the list.</param>
    /// <returns>The predicted vector, or zero when the list has no reference.</returns>
    private static H264FullVector PredictSpatial(H264FullSlice slice, int list, int reference) =>
        reference >= 0 ? H264FullMotion.Predict(slice, list, 0, 0, H264FullTables.MacroblockSize, H264FullMotion.ShapeOther, reference) : new H264FullVector(0, 0);

    /// <summary>Stores the vectors of both lists for one 4x4 block.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="quarter">The quarter.</param>
    /// <param name="subBlock">The 4x4 block inside the quarter.</param>
    /// <param name="vectors">The vectors of list 0 and list 1.</param>
    private static void StoreVectors(H264FullSlice slice, int quarter, int subBlock, H264FullVectorPair vectors)
    {
        var x = ((quarter & 1) << 3) + ((subBlock & 1) << 2);
        var y = ((quarter >> 1) << 3) + ((subBlock >> 1) << 2);
        var area = new H264FullArea(x, y, H264FullTables.BlockSize, H264FullTables.BlockSize);
        H264FullMotion.Store(slice, 0, area, vectors.First, default);
        H264FullMotion.Store(slice, 1, area, vectors.Second, default);
    }

    /// <summary>Works out the reference index of spatial direct prediction for a list from the neighbouring macroblocks.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="list">The reference list.</param>
    /// <returns>The smallest non-negative reference index among the neighbours, or -1.</returns>
    private static int SpatialReference(H264FullSlice slice, int list)
    {
        var left = H264FullMotion.Fetch(slice, list, -1, 0);
        var above = H264FullMotion.Fetch(slice, list, 0, -1);
        var corner = H264FullMotion.Fetch(slice, list, H264FullTables.MacroblockSize, -1);
        if (!corner.Available)
        {
            corner = H264FullMotion.Fetch(slice, list, -1, -1);
        }

        return MinPositive(left.Reference, MinPositive(above.Reference, corner.Reference));
    }

    /// <summary>Takes the smaller of two reference indices when both are valid, otherwise the larger.</summary>
    /// <param name="first">The first index.</param>
    /// <param name="second">The second index.</param>
    /// <returns>The result.</returns>
    private static int MinPositive(int first, int second) => first >= 0 && second >= 0 ? Math.Min(first, second) : Math.Max(first, second);

    /// <summary>Derives temporal direct prediction.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="quarters">The quarters to derive.</param>
    /// <exception cref="InvalidDataException">A direct predicted block refers to a picture that is not in list 0.</exception>
    private static void DeriveTemporal(H264FullSlice slice, int quarters)
    {
        for (var quarter = 0; quarter < H264FullPicture.QuartersPerMacroblock; quarter++)
        {
            if (((quarters >> quarter) & 1) != 0)
            {
                DeriveTemporalQuarter(slice, quarter);
            }
        }
    }

    /// <summary>Derives temporal direct prediction for one quarter.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="quarter">The quarter.</param>
    /// <exception cref="InvalidDataException">The quarter refers to a picture that is not in list 0.</exception>
    private static void DeriveTemporalQuarter(H264FullSlice slice, int quarter)
    {
        ColocatedLocation(slice, quarter, 0, out var firstX, out var firstY);
        var first = H264FullColocated.Find(slice, firstX, firstY);
        var reference0 = first.Reference < 0 ? 0 : MapToList0(slice, first);
        if (reference0 >= slice.ReferenceCount(0))
        {
            throw new InvalidDataException("A direct predicted H.264 block refers to a picture that is not in the list.");
        }

        H264FullMotion.StoreReference(slice, 0, quarter, reference0);
        H264FullMotion.StoreReference(slice, 1, quarter, 0);
        StoreTemporalBlock(slice, quarter, 0, first, reference0);
        for (var subBlock = 1; subBlock < H264FullPicture.QuartersPerMacroblock; subBlock++)
        {
            ColocatedLocation(slice, quarter, subBlock, out var colocatedX, out var colocatedY);
            StoreTemporalBlock(slice, quarter, subBlock, H264FullColocated.Find(slice, colocatedX, colocatedY), reference0);
        }
    }

    /// <summary>Scales the motion of a co-located block and stores it for one 4x4 block.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="quarter">The quarter.</param>
    /// <param name="subBlock">The 4x4 block inside the quarter.</param>
    /// <param name="colocated">The co-located partition.</param>
    /// <param name="reference0">The reference index in list 0.</param>
    private static void StoreTemporalBlock(H264FullSlice slice, int quarter, int subBlock, H264FullColocated colocated, int reference0)
    {
        var vectorY = colocated.Y;
        if (colocated.Scale == H264FullColocated.FrameToField)
        {
            vectorY /= Twice;
        }
        else if (colocated.Scale == H264FullColocated.FieldToFrame)
        {
            vectorY *= Twice;
        }

        var first = slice.ReferenceOf(0, reference0);
        var second = slice.ReferenceOf(1, 0);
        var vector0 = new H264FullVector(colocated.X, vectorY);
        var vector1 = new H264FullVector(0, 0);
        if (!first.LongTerm && second.Order != first.Order)
        {
            var factor = ScaleFactor(ClippedDistance(slice.CurrentOrder, first.Order), ClippedDistance(second.Order, first.Order));
            vector0 = new((((factor * colocated.X) + ScaleRounding) >> ScaleShift), (((factor * vectorY) + ScaleRounding) >> ScaleShift));
            vector1 = new(vector0.X - colocated.X, vector0.Y - vectorY);
        }

        StoreVectors(slice, quarter, subBlock, new(vector0, vector1));
    }
}
