// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The reconstruction parameters from COD.</summary>
/// <param name="Levels">The number of dyadic decomposition levels.</param>
/// <param name="Transform">Whether to apply the inverse component transform.</param>
/// <param name="BlockOptions">The flags from the code-block style byte.</param>
/// <param name="BlockSize">The code-block size before clipping to a subband edge.</param>
/// <param name="Irreversible">Whether COD selects the 9/7 wavelet rather than the reversible 5/3 wavelet.</param>
/// <param name="Order">The progression code from Table A.16.</param>
/// <param name="Layers">The number of quality layers.</param>
/// <param name="Markers">The optional start and required end-of-header markers.</param>
/// <param name="Precincts">The per-resolution precinct sizes.</param>
internal readonly record struct Jpeg2000HeaderCoding(
    int Levels,
    bool Transform,
    byte BlockOptions,
    ImageSize BlockSize,
    bool Irreversible,
    byte Order,
    ushort Layers,
    Jpeg2000PacketMarkers Markers,
    Jpeg2000PrecinctSizes Precincts)
{
    /// <summary>Gets the validated progression order.</summary>
    internal Jpeg2000Progression Progression => (Jpeg2000Progression)Order;

    /// <summary>Gets the code-block coding style.</summary>
    internal Jpeg2000BlockStyle BlockStyle => (Jpeg2000BlockStyle)BlockOptions;

    /// <summary>Gets whether COD selects the Annex J array transform instead of the Part 1 transform.</summary>
    internal bool ArrayTransform { get; init; }
}
