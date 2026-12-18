// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The source and predicted samples of a macroblock being encoded.</summary>
/// <param name="Source">The original picture.</param>
/// <param name="Reconstruction">The picture containing the motion prediction.</param>
/// <param name="Position">The position of the macroblock.</param>
/// <param name="Vector">The selected displacement.</param>
/// <param name="Predictor">The displacement predicted from neighbouring macroblocks.</param>
/// <param name="Quantization">The component quantizers and update for this macroblock.</param>
/// <param name="UsesExtendedVectors">Whether to encode differences using Table D.3.</param>
internal readonly record struct H263MacroblockPrediction(
    VideoFrame Source,
    VideoFrame Reconstruction,
    H263MacroblockPosition Position,
    H263MotionVector Vector,
    H263MotionVector Predictor,
    H263MacroblockQuantization Quantization,
    bool UsesExtendedVectors)
{
    /// <summary>Gets whether this macroblock can use Annex S code tables.</summary>
    internal bool UsesAlternativeInterCodes { get; init; }

    /// <summary>Gets the four transmitted vectors and predictors, or null for a single vector.</summary>
    internal H263FourVectorCoding? FourVectorCoding { get; init; }

    /// <summary>Gets whether a skip flag can represent this prediction when there are no coefficients.</summary>
    internal bool CanSkipWithoutResidual => Vector == default && FourVectorCoding.GetValueOrDefault().Vectors == default && !Quantization.HasUpdate;
}
