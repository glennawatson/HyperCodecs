// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Emf;

/// <summary>Stores nested device contexts on the stack, with pooled growth for deeper recordings.</summary>
internal ref struct EmfSaveStack
{
    /// <summary>The available saved-context slots.</summary>
    private Span<EmfDrawingState> _entries;

    /// <summary>The current rented buffer, if any.</summary>
    private EmfDrawingState[]? _rented;

    /// <summary>The number of populated slots.</summary>
    private int _count;

    /// <summary>Initializes a new instance of the <see cref="EmfSaveStack"/> struct.</summary>
    /// <param name="entries">The initial caller-owned stack storage.</param>
    internal EmfSaveStack(Span<EmfDrawingState> entries) => _entries = entries;

    /// <summary>Saves a snapshot of the current device context.</summary>
    /// <param name="state">The context at the save record.</param>
    internal void Push(scoped in EmfDrawingState state)
    {
        if (_count == _entries.Length)
        {
            Grow();
        }

        _entries[_count] = state;
        _count++;
    }

    /// <summary>Restores a saved context, discarding it and any newer snapshots.</summary>
    /// <param name="relativeIndex">A negative index relative to the top of the playback stack.</param>
    /// <returns>The restored context.</returns>
    /// <exception cref="InvalidDataException">The index does not identify a saved context.</exception>
    internal EmfDrawingState Restore(int relativeIndex)
    {
        if (relativeIndex >= 0 || relativeIndex < -_count)
        {
            throw new InvalidDataException("Invalid enhanced metafile device context restore index.");
        }

        _count += relativeIndex;
        return _entries[_count];
    }

    /// <summary>Returns the rented context buffer if the initial storage was exceeded.</summary>
    internal void Dispose()
    {
        var rented = _rented;
        _rented = null;
        _entries = [];
        _count = 0;
        if (rented is not null)
        {
            ArrayPool<EmfDrawingState>.Shared.Return(rented);
        }
    }

    /// <summary>Rents a larger buffer without retaining any stale pooled storage.</summary>
    private void Grow()
    {
        var newBuffer = ArrayPool<EmfDrawingState>.Shared.Rent(Math.Max(1, checked(_entries.Length + _entries.Length)));
        _entries.CopyTo(newBuffer);
        var rented = _rented;
        _rented = newBuffer;
        _entries = newBuffer;
        if (rented is not null)
        {
            ArrayPool<EmfDrawingState>.Shared.Return(rented);
        }
    }
}
