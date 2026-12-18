// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H265;

/// <summary>The loop filter settings of a slice.</summary>
/// <param name="Disabled">Whether the deblocking filter is off.</param>
/// <param name="BetaOffsetDividedBy2">Half the offset of the filter strength threshold.</param>
/// <param name="ClippingThresholdOffsetDividedBy2">Half the offset of the clipping threshold.</param>
/// <param name="LoopFilterAcrossSlices">Whether the loop filters may cross the left and upper edges of the slice.</param>
[DebuggerDisplay("H265SliceDeblocking: {Disabled}, {BetaOffsetDividedBy2}")]
public readonly record struct H265SliceDeblocking(bool Disabled, int BetaOffsetDividedBy2, int ClippingThresholdOffsetDividedBy2, bool LoopFilterAcrossSlices);
