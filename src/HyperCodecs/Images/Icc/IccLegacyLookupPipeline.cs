// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Icc;

/// <summary>Borrows the validated input, grid, and output lookups.</summary>
/// <param name="input">The input tone tables.</param>
/// <param name="clut">The multidimensional table.</param>
/// <param name="output">The output tone tables.</param>
/// <param name="shape">The validated layout.</param>
/// <param name="matrix">The matrix used with a PCSXYZ source.</param>
internal readonly ref struct IccLegacyLookupPipeline(ReadOnlySpan<byte> input, IccLookupGrid clut, ReadOnlySpan<byte> output, IccLegacyLookupShape shape, scoped in IccRgbMatrix matrix)
{
    /// <summary>Gets the input tone tables.</summary>
    internal ReadOnlySpan<byte> Input { get; } = input;

    /// <summary>Gets the validated grid.</summary>
    internal IccLookupGrid Clut { get; } = clut;

    /// <summary>Gets the output tone tables.</summary>
    internal ReadOnlySpan<byte> Output { get; } = output;

    /// <summary>Gets the lookup format and channel layout.</summary>
    internal IccLegacyLookupShape Shape { get; } = shape;

    /// <summary>Gets the optional XYZ matrix.</summary>
    internal IccRgbMatrix Matrix { get; } = matrix;
}
