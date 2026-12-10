// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>
/// A colour adjustment: each output channel is a weighted sum of the straight input colour plus an offset, and alpha is scaled.
/// Adjustments combine with <see cref="Then"/> into one matrix, so any chain costs a single pass over the pixels.
/// </summary>
/// <param name="Red">How the output red is made.</param>
/// <param name="Green">How the output green is made.</param>
/// <param name="Blue">How the output blue is made.</param>
/// <param name="Alpha">The factor applied to alpha, from 0 to 1.</param>
[DebuggerDisplay("ImageColorMatrix Red {Red}, Green {Green}, Blue {Blue}, Alpha × {Alpha}")]
public readonly record struct ImageColorMatrix(ImageColorRow Red, ImageColorRow Green, ImageColorRow Blue, float Alpha)
{
    /// <summary>Gets the adjustment that changes nothing.</summary>
    public static ImageColorMatrix Identity { get; } = new(new(1, 0, 0, 0), new(0, 1, 0, 0), new(0, 0, 1, 0), 1);

    /// <summary>Gets a value indicating whether the adjustment changes nothing.</summary>
    public bool IsIdentity => this == Identity;

    /// <summary>Combines this adjustment with one applied after it.</summary>
    /// <param name="next">The adjustment applied to this one's output.</param>
    /// <returns>One adjustment with the same effect as both in order.</returns>
    public ImageColorMatrix Then(in ImageColorMatrix next) =>
        new(Combine(next.Red), Combine(next.Green), Combine(next.Blue), Alpha * next.Alpha);

    /// <summary>Feeds this adjustment's output rows into one row of the next adjustment.</summary>
    /// <param name="row">The row of the next adjustment.</param>
    /// <returns>The combined row.</returns>
    private ImageColorRow Combine(ImageColorRow row) =>
        new(
            (row.Red * Red.Red) + (row.Green * Green.Red) + (row.Blue * Blue.Red),
            (row.Red * Red.Green) + (row.Green * Green.Green) + (row.Blue * Blue.Green),
            (row.Red * Red.Blue) + (row.Green * Green.Blue) + (row.Blue * Blue.Blue),
            (row.Red * Red.Offset) + (row.Green * Green.Offset) + (row.Blue * Blue.Offset) + row.Offset);
}
