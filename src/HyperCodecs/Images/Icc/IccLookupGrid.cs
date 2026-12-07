// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Icc;

/// <summary>Borrows validated ICC lookup values with uniform or per-axis dimensions.</summary>
/// <param name="values">The complete table in wire order.</param>
/// <param name="bytes">The bytes per sample.</param>
/// <param name="uniformPoints">The uniform grid size, or zero when dimensions are explicit.</param>
/// <param name="dimensions">The per-axis sizes for a variable grid.</param>
internal readonly ref struct IccLookupGrid(ReadOnlySpan<byte> values, int bytes, int uniformPoints, ReadOnlySpan<byte> dimensions)
{
    /// <summary>The grid sizes when the axes have different lengths.</summary>
    private readonly ReadOnlySpan<byte> _dimensions = dimensions;

    /// <summary>Gets the table's bounded wire data.</summary>
    internal ReadOnlySpan<byte> Values { get; } = values;

    /// <summary>Gets the byte count of one channel sample.</summary>
    internal int Bytes { get; } = bytes;

    /// <summary>Gets the number of points on a particular axis.</summary>
    /// <param name="index">The zero-based input channel.</param>
    /// <returns>The axis's point count.</returns>
    internal int Points(int index) => uniformPoints == 0 ? _dimensions[index] : uniformPoints;
}
