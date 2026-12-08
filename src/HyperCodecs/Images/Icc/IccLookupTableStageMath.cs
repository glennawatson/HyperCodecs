// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Icc;

/// <summary>Applies the three-channel stages shared by ICC.1 AToB and BToA lookup tables.</summary>
internal static class IccLookupTableStageMath
{
    /// <summary>The third profile connection space lane.</summary>
    private const int Third = IccLookupColorLookupTable.ProfileConnectionSpaceChannels - 1;

    /// <summary>Applies the M or B curve set after clipping to its encoded domain.</summary>
    /// <param name="tag">The element containing the sampled bytes.</param>
    /// <param name="curves">The three tone curves in profile connection space channel order.</param>
    /// <param name="color">The three inputs to the curve set.</param>
    /// <returns>The transformed lanes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<float> ApplyCurves(ReadOnlySpan<byte> tag, ReadOnlySpan<IccCurveDefinition> curves, Vector128<float> color) => Vector128.Create(
        curves[0].Evaluate(tag, IccLookupColorLookupTable.Unit(color.GetElement(0))),
        curves[1].Evaluate(tag, IccLookupColorLookupTable.Unit(color.GetElement(1))),
        curves[Third].Evaluate(tag, IccLookupColorLookupTable.Unit(color.GetElement(Third))),
        0);

    /// <summary>Applies the affine matrix before the next curve set.</summary>
    /// <param name="pipeline">The matrix and translations.</param>
    /// <param name="color">The colour entering the matrix.</param>
    /// <returns>The adjusted values before clipping into the next curves.</returns>
    internal static Vector128<float> ApplyMatrix(scoped in IccLookupTableStages pipeline, Vector128<float> color)
    {
        var adjusted = pipeline.Matrix.Multiply(color.GetElement(0), color.GetElement(1), color.GetElement(Third));
        var bias = pipeline.Bias;
        return Vector128.Create((float)(adjusted.X + bias.X), (float)(adjusted.Y + bias.Y), (float)(adjusted.Z + bias.Z), 0);
    }
}
