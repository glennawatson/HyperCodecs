// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Imaging;

/// <summary>
/// Working rows for a resample, in arrays from the shared pool: a few source rows already resampled across, kept in a ring so a result
/// row finds every row it needs, plus one widened source row. The one owner disposes it once; copies share the arrays.
/// </summary>
/// <param name="Slots">The rows the ring keeps, the most source rows any result row uses.</param>
/// <param name="ResultFloats">The channel values in a result row.</param>
/// <param name="SourceFloats">The channel values in a source row.</param>
/// <param name="Indices">The source row each slot holds, or -1, then room for one result row's source row offsets.</param>
/// <param name="Floats">The slots, then the widened source row.</param>
[DebuggerDisplay("ResampleRing Slots {Slots}, ResultFloats {ResultFloats}, SourceFloats {SourceFloats}, Indices {Indices}")]
internal readonly record struct ResampleRing(int Slots, int ResultFloats, int SourceFloats, int[] Indices, float[] Floats) : IDisposable
{
    /// <summary>Gets every slot's channel values, one slot after another.</summary>
    internal ReadOnlySpan<float> Rows => Floats.AsSpan(0, Slots * ResultFloats);

    /// <summary>Gets the widened source row.</summary>
    internal Span<float> Source => Floats.AsSpan(Slots * ResultFloats, SourceFloats);

    /// <summary>Gets room for where each of one result row's source rows starts in <see cref="Rows"/>.</summary>
    internal Span<int> Offsets => Indices.AsSpan(Slots, Slots);

    /// <inheritdoc/>
    public void Dispose()
    {
        ArrayPool<int>.Shared.Return(Indices);
        ArrayPool<float>.Shared.Return(Floats);
    }

    /// <summary>Rents the arrays for a ring.</summary>
    /// <param name="slots">The rows the ring keeps.</param>
    /// <param name="resultFloats">The channel values in a result row.</param>
    /// <param name="sourceFloats">The channel values in a source row.</param>
    /// <returns>The ring, which the caller disposes once.</returns>
    internal static ResampleRing Rent(int slots, int resultFloats, int sourceFloats)
    {
        var indices = ArrayPool<int>.Shared.Rent(checked(slots + slots));
        indices.AsSpan(0, slots).Fill(-1);
        return new(slots, resultFloats, sourceFloats, indices, ArrayPool<float>.Shared.Rent(checked((slots * resultFloats) + sourceFloats)));
    }

    /// <summary>Gets where a source row's slot starts in <see cref="Rows"/>.</summary>
    /// <param name="row">The source row.</param>
    /// <returns>The offset in channel values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int Offset(int row) => row % Slots * ResultFloats;

    /// <summary>Gets the slot for a source row.</summary>
    /// <param name="row">The source row.</param>
    /// <returns>The slot's channel values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Span<float> Row(int row) => Floats.AsSpan(Offset(row), ResultFloats);

    /// <summary>Gets a value indicating whether a source row is already in its slot.</summary>
    /// <param name="row">The source row.</param>
    /// <returns><see langword="true"/> when the slot holds the row.</returns>
    internal bool Holds(int row) => Indices[row % Slots] == row;

    /// <summary>Records that a slot now holds a source row.</summary>
    /// <param name="row">The source row.</param>
    internal void Hold(int row) => Indices[row % Slots] = row;
}
