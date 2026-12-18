// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H265;

/// <summary>The range extension tools of a sequence parameter set (7.3.2.2.2).</summary>
/// <param name="TransformSkipRotation">Whether skipped 4x4 residuals of intra blocks are rotated.</param>
/// <param name="TransformSkipContext">Whether skipped residuals use their own significance context.</param>
/// <param name="ImplicitResidualDifferentialPulseCodeModulation">Whether intra blocks that skip the transform use residual DPCM chosen by the prediction mode.</param>
/// <param name="ExplicitResidualDifferentialPulseCodeModulation">Whether inter blocks that skip the transform may signal residual DPCM.</param>
/// <param name="ExtendedPrecision">Whether coefficient and weight precision grows with the bit depth.</param>
/// <param name="IntraSmoothingDisabled">Whether the intra reference smoothing filter is off.</param>
/// <param name="HighPrecisionOffsets">Whether weighted prediction offsets have the bit depth of the samples.</param>
/// <param name="PersistentRice">Whether the Rice parameter carries over between blocks.</param>
/// <param name="CabacBypassAlignment">Whether bypass bins are aligned before coefficient values.</param>
[DebuggerDisplay("H265RangeTools: {TransformSkipRotation}, {TransformSkipContext}")]
public readonly record struct H265RangeTools(
    bool TransformSkipRotation,
    bool TransformSkipContext,
    bool ImplicitResidualDifferentialPulseCodeModulation,
    bool ExplicitResidualDifferentialPulseCodeModulation,
    bool ExtendedPrecision,
    bool IntraSmoothingDisabled,
    bool HighPrecisionOffsets,
    bool PersistentRice,
    bool CabacBypassAlignment);
