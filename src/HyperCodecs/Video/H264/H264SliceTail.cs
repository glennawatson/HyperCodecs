// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H264;

/// <summary>The end of a slice header: the CABAC initialisation, the quantiser change and the deblocking control.</summary>
/// <param name="ContextAdaptiveBinaryArithmeticCodingInitialisationIndicator">The number that picks the table CABAC contexts start from.</param>
/// <param name="QuantiserDelta">The change of the quantiser from the picture's start.</param>
/// <param name="DisableDeblockingFilterIndicator">What the deblocking filter does at this slice's edges: 0 filters, 1 not at all, 2 not across slice edges.</param>
/// <param name="AlphaC0OffsetDividedBy2">The offset of the filter strength, divided by 2.</param>
/// <param name="BetaOffsetDividedBy2">The offset of the filter threshold, divided by 2.</param>
/// <param name="SwitchingPredictedForSwitch">Whether an SP slice decodes as a switching picture.</param>
/// <param name="SwitchingQuantiserDelta">The change of the switching quantiser of an SP or SI slice from the picture's start.</param>
/// <param name="SliceGroupChangeCycle">How far evolving slice groups have grown, in steps.</param>
[DebuggerDisplay("H264SliceTail: {ContextAdaptiveBinaryArithmeticCodingInitialisationIndicator}, {QuantiserDelta}")]
public readonly record struct H264SliceTail(
    int ContextAdaptiveBinaryArithmeticCodingInitialisationIndicator,
    int QuantiserDelta,
    int DisableDeblockingFilterIndicator,
    int AlphaC0OffsetDividedBy2,
    int BetaOffsetDividedBy2,
    bool SwitchingPredictedForSwitch,
    int SwitchingQuantiserDelta,
    int SliceGroupChangeCycle);
