// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Holds the tile's coefficient planes in exactly one numeric representation.</summary>
/// <param name="narrow">The 32-bit coefficient buffer for ordinary decoding.</param>
/// <param name="wide">The 64-bit coefficient buffer for wide reversible decoding.</param>
internal readonly ref struct Jpeg2000TileCoefficientBuffer(Span<int> narrow, Span<long> wide)
{
    /// <summary>The 32-bit buffer, or empty for wide decoding.</summary>
    private readonly Span<int> _narrow = narrow;

    /// <summary>The 64-bit buffer, or empty for ordinary decoding.</summary>
    private readonly Span<long> _wide = wide;

    /// <summary>Gets whether the coefficients use 64-bit storage.</summary>
    internal bool IsWide => !_wide.IsEmpty;

    /// <summary>Gets whether there is no coefficient storage to render.</summary>
    internal bool IsEmpty => _narrow.IsEmpty && _wide.IsEmpty;

    /// <summary>Clears the coefficient workspace for the next tile.</summary>
    internal void Clear()
    {
        _narrow.Clear();
        _wide.Clear();
    }

    /// <summary>Gets the coefficient buffer and stride of one component.</summary>
    /// <param name="offset">The first coefficient of the component.</param>
    /// <param name="length">The number of coefficients in the plane.</param>
    /// <param name="width">The number of coefficients per row.</param>
    /// <returns>A view of the selected coefficient plane.</returns>
    internal Jpeg2000TileComponentPlane GetPlane(int offset, int length, int width) =>
        IsWide ? new(_wide.Slice(offset, length), width) : new(_narrow.Slice(offset, length), width);
}
