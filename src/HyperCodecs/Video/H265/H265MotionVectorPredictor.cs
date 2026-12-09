// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>Derives the motion vector predictor of a prediction block that is not coded in merge mode (8.5.3.2.6).</summary>
internal static class H265MotionVectorPredictor
{
    /// <summary>Derives the predictor.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="block">The prediction block.</param>
    /// <param name="request">The reference list and index the vector is for, and which list entry to pick.</param>
    /// <returns>The predictor.</returns>
    internal static MotionVector Derive(H265SliceContext context, in H265PredictionUnitBlock block, H265MotionVectorPredictorRequest request)
    {
        var spatial = FindSpatial(context, block, request);

        // Two different spatial candidates fill the list, so the temporal candidate is not used.
        if (spatial.Distinct)
        {
            return request.MotionVectorPredictorFlag == 0 ? spatial.A : spatial.B;
        }

        if (spatial.Any && request.MotionVectorPredictorFlag == 0)
        {
            return spatial.First;
        }

        // The list is the spatial candidate if any, then the temporal candidate, then zero vectors.
        return request.MotionVectorPredictorFlag <= (spatial.Any ? 1 : 0) && H265TemporalMotion.TryGet(context, block.Area, request.List, request.ReferenceIndex, out var collocatedVector)
            ? collocatedVector
            : default;
    }

    /// <summary>Finds the candidates on the left and above (8.5.3.2.7).</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="block">The prediction block.</param>
    /// <param name="request">The reference list and index the vector is for.</param>
    /// <returns>The candidates.</returns>
    private static H265SpatialMotionVectorPredictor FindSpatial(H265SliceContext context, in H265PredictionUnitBlock block, H265MotionVectorPredictorRequest request)
    {
        var search = new H265MotionVectorPredictorSearch(context, block, request.List, request.ReferenceIndex);
        var foundA = search.FindLeft(out var motionVectorA);
        var foundB = search.FindAbove(out var motionVectorB);
        if (search.IsScaled)
        {
            return new(foundA, motionVectorA, foundB, motionVectorB);
        }

        var promoted = foundB || foundA;
        var left = foundB ? motionVectorB : motionVectorA;
        foundB = search.FindAboveScaled(out motionVectorB);
        return new(promoted, left, foundB, motionVectorB);
    }
}
