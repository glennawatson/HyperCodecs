// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H265;

/// <summary>The range extension settings of a picture parameter set (7.3.2.3.2).</summary>
/// <param name="Log2MaximumTransformSkipSize">The base 2 logarithm of the largest block that may skip the transform.</param>
/// <param name="CrossComponentPrediction">Whether chroma residuals are predicted from luma residuals.</param>
/// <param name="ChromaQuantiserOffsetListEnabled">Whether coding units may pick a chroma quantiser offset from a list.</param>
/// <param name="DifferenceCodingUnitChromaQuantiserOffsetDepth">How many levels below the coding tree block the chroma offset may change.</param>
/// <param name="ChromaBlueQuantiserOffsetList">The Cb offsets a coding unit may pick.</param>
/// <param name="ChromaRedQuantiserOffsetList">The Cr offsets a coding unit may pick.</param>
/// <param name="Log2SampleAdaptiveOffsetOffsetScaleLuma">The shift applied to luma sample adaptive offsets.</param>
/// <param name="Log2SampleAdaptiveOffsetOffsetScaleChroma">The shift applied to chroma sample adaptive offsets.</param>
[DebuggerDisplay("H265PictureParameterSetRange: {Log2MaximumTransformSkipSize}, {CrossComponentPrediction}")]
public sealed record H265PictureParameterSetRange(
    int Log2MaximumTransformSkipSize,
    bool CrossComponentPrediction,
    bool ChromaQuantiserOffsetListEnabled,
    int DifferenceCodingUnitChromaQuantiserOffsetDepth,
    int[] ChromaBlueQuantiserOffsetList,
    int[] ChromaRedQuantiserOffsetList,
    int Log2SampleAdaptiveOffsetOffsetScaleLuma,
    int Log2SampleAdaptiveOffsetOffsetScaleChroma);
