// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H265;

/// <summary>The deblocking filter settings of a picture parameter set.</summary>
/// <param name="OverrideEnabled">Whether slice headers may replace these settings.</param>
/// <param name="Disabled">Whether the filter is off.</param>
/// <param name="BetaOffsetDividedBy2">Half the offset of the filter strength threshold.</param>
/// <param name="ClippingThresholdOffsetDividedBy2">Half the offset of the clipping threshold.</param>
[DebuggerDisplay("H265PictureParameterSetDeblocking: {OverrideEnabled}, {Disabled}")]
public readonly record struct H265PictureParameterSetDeblocking(bool OverrideEnabled, bool Disabled, int BetaOffsetDividedBy2, int ClippingThresholdOffsetDividedBy2);
