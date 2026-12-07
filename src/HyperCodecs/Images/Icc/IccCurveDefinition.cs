// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Icc;

/// <summary>A validated ICC curve whose sample table, if any, remains in the source tag.</summary>
/// <param name="Offset">The sample table offset in the tag.</param>
/// <param name="Length">The sample table length in bytes, zero for a power curve, or minus one for identity.</param>
/// <param name="Power">The power coefficients for a curve with no sample table.</param>
internal readonly record struct IccCurveDefinition(int Offset, int Length, IccPowerCurve Power)
{
    /// <summary>Borrows the validated curve from its source tag.</summary>
    /// <param name="tag">The original source tag.</param>
    /// <returns>The sampled or parametric curve.</returns>
    internal IccToneCurve Borrow(ReadOnlySpan<byte> tag) => Length <= 0 ? new(Power, Length < 0) : new(tag.Slice(Offset, Length));

    /// <summary>Evaluates a device sample against the curve.</summary>
    /// <param name="tag">The original source tag.</param>
    /// <param name="value">The normalized device sample.</param>
    /// <returns>The transformed value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal float Evaluate(ReadOnlySpan<byte> tag, float value) => Length switch
    {
        -1 => value,
        0 => (float)Power.Evaluate(value),
        _ => (float)IccToneCurve.EvaluateSamples(tag.Slice(Offset, Length), value),
    };
}
