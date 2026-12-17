// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H265;

/// <summary>The on or off settings of a picture parameter set.</summary>
/// <param name="DependentSlices">Whether a slice may be split into dependent slice segments.</param>
/// <param name="OutputFlagPresent">Whether slice headers say if the picture is output.</param>
/// <param name="SignDataHiding">Whether the sign of one coefficient per group is inferred from the parity of the group.</param>
/// <param name="CabacInitializationPresent">Whether slice headers may swap the CABAC initialisation tables.</param>
/// <param name="ConstrainedIntraPrediction">Whether intra prediction may use only intra coded neighbours.</param>
/// <param name="TransformSkip">Whether 4x4 blocks may skip the transform.</param>
/// <param name="SliceChromaQuantiserOffsetsPresent">Whether slice headers carry chroma quantiser offsets.</param>
/// <param name="WeightedPrediction">Whether P slices use weighted prediction.</param>
/// <param name="WeightedBidirectionalPrediction">Whether B slices use weighted prediction.</param>
/// <param name="TransformQuantizationBypass">Whether coding units may skip transform and quantisation.</param>
/// <param name="EntropyCodingSync">Whether CABAC state is synchronised at the start of each row of coding tree blocks.</param>
/// <param name="LoopFilterAcrossSlices">Whether the loop filters may cross slice edges.</param>
/// <param name="ListsModificationPresent">Whether slice headers may reorder the reference lists.</param>
/// <param name="SliceHeaderExtensionPresent">Whether slice headers carry extension bytes.</param>
[DebuggerDisplay("H265PictureParameterSetFlags: {DependentSlices}, {OutputFlagPresent}")]
public readonly record struct H265PictureParameterSetFlags(
    bool DependentSlices,
    bool OutputFlagPresent,
    bool SignDataHiding,
    bool CabacInitializationPresent,
    bool ConstrainedIntraPrediction,
    bool TransformSkip,
    bool SliceChromaQuantiserOffsetsPresent,
    bool WeightedPrediction,
    bool WeightedBidirectionalPrediction,
    bool TransformQuantizationBypass,
    bool EntropyCodingSync,
    bool LoopFilterAcrossSlices,
    bool ListsModificationPresent,
    bool SliceHeaderExtensionPresent);
