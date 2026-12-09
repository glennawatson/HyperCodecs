// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H264;

/// <summary>A picture parameter set: what is the same for the slices of a picture.</summary>
/// <param name="Identifier">The set's number.</param>
/// <param name="SequenceParameterSetIdentifier">The number of the sequence parameter set it belongs to.</param>
/// <param name="ContextAdaptiveBinaryArithmeticCoding">Whether macroblocks are coded with CABAC rather than CAVLC.</param>
/// <param name="BottomFieldPictureOrderPresent">Whether slice headers carry the picture order count of the bottom field.</param>
/// <param name="NumberReferenceIndexList0Default">The default number of reference pictures in list 0.</param>
/// <param name="NumberReferenceIndexList1Default">The default number of reference pictures in list 1.</param>
/// <param name="WeightedPrediction">Whether P slices use explicit weighted prediction.</param>
/// <param name="WeightedBidirectionalPredictionIndicator">How B slices weight their predictions: 0 not at all, 1 explicitly, 2 by distance.</param>
/// <param name="PictureInitialisationQuantiser">The quantiser slices start from.</param>
/// <param name="ChromaQuantiserOffset">The offset of the Cb quantiser from the luma quantiser.</param>
/// <param name="SecondChromaQuantiserOffset">The offset of the Cr quantiser from the luma quantiser.</param>
/// <param name="DeblockingControlPresent">Whether slice headers control the deblocking filter.</param>
/// <param name="ConstrainedIntraPrediction">Whether intra prediction may use only intra neighbours.</param>
/// <param name="RedundantPictureCountPresent">Whether slice headers carry the redundant picture count.</param>
/// <param name="Transform8x8">Whether macroblocks may use the 8x8 transform.</param>
/// <param name="Scaling">The scaling lists the picture uses.</param>
/// <param name="PictureInitialisationSwitchingQuantiser">The quantiser SP and SI slices start their switching quantiser from.</param>
/// <param name="SliceGroups">How the picture splits into slice groups, or <see langword="null"/> when it is one slice group.</param>
[DebuggerDisplay("H264PictureParameterSet: identifier {Identifier}, sequence {SequenceParameterSetIdentifier}, arithmetic coding {ContextAdaptiveBinaryArithmeticCoding}")]
internal sealed record H264PictureParameterSet(
    int Identifier,
    int SequenceParameterSetIdentifier,
    bool ContextAdaptiveBinaryArithmeticCoding,
    bool BottomFieldPictureOrderPresent,
    int NumberReferenceIndexList0Default,
    int NumberReferenceIndexList1Default,
    bool WeightedPrediction,
    int WeightedBidirectionalPredictionIndicator,
    int PictureInitialisationQuantiser,
    int ChromaQuantiserOffset,
    int SecondChromaQuantiserOffset,
    bool DeblockingControlPresent,
    bool ConstrainedIntraPrediction,
    bool RedundantPictureCountPresent,
    bool Transform8x8,
    H264ScalingLists Scaling,
    int PictureInitialisationSwitchingQuantiser,
    H264SliceGroups? SliceGroups);
