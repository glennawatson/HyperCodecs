// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.ProRes;

/// <summary>One tightly packed component plane and its displayed dimensions.</summary>
/// <param name="samples">The source samples in row order.</param>
/// <param name="width">The row width in samples.</param>
/// <param name="height">The number of rows.</param>
internal readonly ref struct ProResPlane(ReadOnlySpan<ushort> samples, int width, int height)
{
    /// <summary>The tightly packed samples in row order.</summary>
    private readonly ReadOnlySpan<ushort> _samples = samples;

    /// <summary>Gets the number of available samples per row.</summary>
    internal int Width { get; } = width;

    /// <summary>Returns one row, repeating the final row if the coded image extends beyond it.</summary>
    /// <param name="row">The coded row index.</param>
    /// <returns>The display-width row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ReadOnlySpan<ushort> GetPaddedRow(int row) => _samples.Slice(Math.Min(row, height - 1) * Width, Width);
}
