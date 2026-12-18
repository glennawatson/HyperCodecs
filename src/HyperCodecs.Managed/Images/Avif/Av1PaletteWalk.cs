// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Avif;

/// <summary>Visits palette indices after the first literal, walking each diagonal from right to left.</summary>
/// <param name="size">The padded map dimensions.</param>
/// <param name="cancellationToken">Cancels between diagonals.</param>
internal ref struct Av1PaletteWalk(ImageSize size, CancellationToken cancellationToken)
{
    /// <summary>The current diagonal, starting after the first literal.</summary>
    private int _diagonal;

    /// <summary>The current column on that diagonal.</summary>
    private int _column;

    /// <summary>The leftmost column on that diagonal.</summary>
    private int _last;

    /// <summary>Gets the palette position for the next coded index.</summary>
    internal readonly Av1PalettePosition Current => new(_diagonal - _column, _column);

    /// <summary>Advances in coding order until all diagonals are exhausted.</summary>
    /// <returns>Whether another palette index is available.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool MoveNext()
    {
        if (_column > _last)
        {
            _column--;
            return true;
        }

        _diagonal++;
        if (_diagonal >= size.Width + size.Height - 1)
        {
            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();
        _column = Math.Min(_diagonal, size.Width - 1);
        _last = Math.Max(0, _diagonal - size.Height + 1);
        return true;
    }
}
