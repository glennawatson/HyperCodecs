// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Selects the destination of the tile's computed coefficients.</summary>
/// <param name="planes">The in-place coefficient planes, or empty for a row consumer.</param>
/// <param name="bands">The row geometry output, or empty to decode the planes immediately.</param>
/// <param name="componentMask">The components whose codewords are needed.</param>
internal readonly ref struct Jpeg2000PacketTarget(Jpeg2000TileCoefficientBuffer planes, Span<Jpeg2000RowBlockIndexBand> bands, uint componentMask)
{
    /// <summary>Gets the full sample planes when decoding immediately.</summary>
    internal Jpeg2000TileCoefficientBuffer Planes { get; } = planes;

    /// <summary>Gets the subband layout table when retaining compressed blocks.</summary>
    internal Span<Jpeg2000RowBlockIndexBand> Bands { get; } = bands;

    /// <summary>Gets the mask of components whose coefficients can be retained.</summary>
    internal uint ComponentMask { get; } = componentMask;
}
