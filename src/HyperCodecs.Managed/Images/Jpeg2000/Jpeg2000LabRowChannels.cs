// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Holds one row of mapped CIELab and opacity samples.</summary>
/// <param name="lightness">The L* codes.</param>
/// <param name="greenRed">The a* codes.</param>
/// <param name="blueYellow">The b* codes.</param>
/// <param name="alpha">The optional opacity samples.</param>
internal readonly ref struct Jpeg2000LabRowChannels(Jpeg2000RowChannel lightness, Jpeg2000RowChannel greenRed, Jpeg2000RowChannel blueYellow, Jpeg2000RowChannel alpha)
{
    /// <summary>Gets the L* codes.</summary>
    internal Jpeg2000RowChannel Lightness { get; } = lightness;

    /// <summary>Gets the a* codes.</summary>
    internal Jpeg2000RowChannel GreenRed { get; } = greenRed;

    /// <summary>Gets the b* codes.</summary>
    internal Jpeg2000RowChannel BlueYellow { get; } = blueYellow;

    /// <summary>Gets the opacity samples.</summary>
    internal Jpeg2000RowChannel Alpha { get; } = alpha;
}
