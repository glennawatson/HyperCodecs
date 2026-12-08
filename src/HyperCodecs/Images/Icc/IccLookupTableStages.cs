// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Icc;

/// <summary>Borrows a validated lutAToBType or lutBToAType tag and its optional lookup grid.</summary>
/// <param name="tag">The validated tag bytes.</param>
/// <param name="offsets">The processing stage offsets.</param>
/// <param name="channels">The number of device channels.</param>
/// <param name="grid">The optional colour lookup grid.</param>
/// <param name="matrix">The linear part of the matrix stage.</param>
/// <param name="bias">The three offsets applied after the linear matrix.</param>
internal readonly ref struct IccLookupTableStages(ReadOnlySpan<byte> tag, IccLookupTableOffsets offsets, int channels, IccLookupGrid grid, scoped in IccRedGreenBlueMatrix matrix, IccXyz bias)
{
    /// <summary>Gets the tag bytes backing all sampled curve values.</summary>
    internal ReadOnlySpan<byte> Tag { get; } = tag;

    /// <summary>Gets the stage offsets.</summary>
    internal IccLookupTableOffsets Offsets { get; } = offsets;

    /// <summary>Gets the device channel count.</summary>
    internal int Channels { get; } = channels;

    /// <summary>Gets the validated grid when present.</summary>
    internal IccLookupGrid Grid { get; } = grid;

    /// <summary>Gets the linear matrix.</summary>
    internal IccRedGreenBlueMatrix Matrix { get; } = matrix;

    /// <summary>Gets the matrix stage's additive component.</summary>
    internal IccXyz Bias { get; } = bias;
}
