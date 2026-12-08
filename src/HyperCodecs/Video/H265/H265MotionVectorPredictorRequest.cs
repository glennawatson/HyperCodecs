// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>What a motion vector predictor is wanted for.</summary>
/// <param name="List">The reference list, 0 or 1.</param>
/// <param name="ReferenceIndex">The reference index in that list.</param>
/// <param name="MotionVectorPredictorFlag">Which of the two predictors to pick.</param>
internal readonly record struct H265MotionVectorPredictorRequest(int List, int ReferenceIndex, int MotionVectorPredictorFlag);
