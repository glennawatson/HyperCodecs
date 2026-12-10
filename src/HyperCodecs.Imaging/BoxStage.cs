// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Imaging;

/// <summary>
/// One vertical box average fed a row at a time. Each row is written into its ring slot and added to a running total; once the rows a
/// result row covers are in, the total is that row's sum, and the row that leaves the box is taken away. It holds one box of rows.
/// </summary>
/// <remarks>It is a mutable struct so a blur allocates nothing: keep it in one local and pass it by reference, never in a <c>using</c>, which would copy it.</remarks>
[DebuggerDisplay("BoxStage")]
internal record struct BoxStage : IDisposable
{
    /// <summary>The box.</summary>
    private readonly BoxReach _reach;

    /// <summary>The number of rows.</summary>
    private readonly int _height;

    /// <summary>The floats in a row.</summary>
    private readonly int _rowFloats;

    /// <summary>The ring of rows, from the pool.</summary>
    private readonly float[] _ring;

    /// <summary>The running total, from the pool.</summary>
    private readonly float[] _total;

    /// <summary>The last row added.</summary>
    private int _added = -1;

    /// <summary>The next result row.</summary>
    private int _next;

    /// <summary>Initializes a new instance of the <see cref="BoxStage"/> class with a zero total.</summary>
    /// <param name="reach">The box.</param>
    /// <param name="height">The number of rows.</param>
    /// <param name="rowFloats">The floats in a row.</param>
    internal BoxStage(BoxReach reach, int height, int rowFloats)
    {
        _reach = reach;
        _height = height;
        _rowFloats = rowFloats;
        _ring = ArrayPool<float>.Shared.Rent(Math.Max(1, checked(Math.Min(height, reach.Size) * rowFloats)));
        _total = ArrayPool<float>.Shared.Rent(Math.Max(1, rowFloats));
        Total.Clear();
    }

    /// <summary>Gets the running total, which is the sum of the next result row after <see cref="TryNext"/> returns true.</summary>
    internal Span<float> Total => _total.AsSpan(0, _rowFloats);

    /// <summary>Returns the ring and the total to the pool.</summary>
    public void Dispose()
    {
        ArrayPool<float>.Shared.Return(_ring);
        ArrayPool<float>.Shared.Return(_total);
    }

    /// <summary>Gets the ring slot a row is written into before <see cref="Add"/>.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The slot.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Span<float> Slot(int row) => _ring.AsSpan(row % Math.Min(_height, _reach.Size) * _rowFloats, _rowFloats);

    /// <summary>Adds the row written into its slot to the total.</summary>
    /// <param name="row">The row, one more than the last.</param>
    internal void Add(int row)
    {
        FloatBoxRows.Add(Total, Slot(row));
        _added = row;
    }

    /// <summary>Checks whether every row the next result row covers is in the total.</summary>
    /// <param name="row">The next result row.</param>
    /// <param name="scale">One over the rows it covers.</param>
    /// <returns>Whether the result row is ready.</returns>
    internal bool TryNext(out int row, out float scale)
    {
        row = _next;
        scale = 0;
        if (_next >= _height || (_next + _reach.After > _added && _added != _height - 1))
        {
            return false;
        }

        scale = 1F / _reach.Covered(_next, _height);
        return true;
    }

    /// <summary>Moves on from the result row <see cref="TryNext"/> returned, taking away the row that leaves its box.</summary>
    internal void Advance()
    {
        var leaving = _next - _reach.Before;
        _next++;
        if (leaving >= 0)
        {
            FloatBoxRows.Subtract(Total, Slot(leaving));
        }
    }
}
