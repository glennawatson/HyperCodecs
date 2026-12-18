// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Icc;

/// <summary>The validated offsets of an ICC multi-stage lookup table. Zero denotes an absent stage.</summary>
/// <param name="ProfileConnectionSpaceCurves">The B curve set.</param>
/// <param name="Matrix">The affine matrix.</param>
/// <param name="MatrixCurves">The M curve set.</param>
/// <param name="Grid">The multidimensional lookup.</param>
/// <param name="DeviceCurves">The A curve set.</param>
internal readonly record struct IccLookupTableOffsets(int ProfileConnectionSpaceCurves, int Matrix, int MatrixCurves, int Grid, int DeviceCurves)
{
    /// <summary>Limits a stage to the next distinct offset. Curve sets may share a start.</summary>
    /// <param name="start">The stage start.</param>
    /// <param name="length">The containing tag length.</param>
    /// <returns>The exclusive byte limit of the stage.</returns>
    internal int Limit(int start, int length)
    {
        length = Next(start, ProfileConnectionSpaceCurves, length);
        length = Next(start, Matrix, length);
        length = Next(start, MatrixCurves, length);
        length = Next(start, Grid, length);
        return Next(start, DeviceCurves, length);
    }

    /// <summary>Checks whether an offset is shared with a curve set.</summary>
    /// <param name="offset">The offset of a non-curve stage.</param>
    /// <returns>Whether the stage would overlap a curve set.</returns>
    internal bool SharesCurveStart(int offset) => offset != 0 && (offset == ProfileConnectionSpaceCurves || offset == MatrixCurves || offset == DeviceCurves);

    /// <summary>Selects the nearer offset strictly after the stage start.</summary>
    /// <param name="start">The stage start.</param>
    /// <param name="candidate">The offset being considered.</param>
    /// <param name="limit">The closest offset found so far.</param>
    /// <returns>The new limit.</returns>
    private static int Next(int start, int candidate, int limit) => candidate > start ? Math.Min(candidate, limit) : limit;
}
