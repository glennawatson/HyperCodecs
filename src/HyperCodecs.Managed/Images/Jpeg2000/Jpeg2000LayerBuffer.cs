// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Owns a growable pooled table for the lifetime of one layered tile.</summary>
/// <typeparam name="T">The table element type.</typeparam>
internal ref struct Jpeg2000LayerBuffer<T>
    where T : unmanaged
{
    /// <summary>The smallest backing array request.</summary>
    private const int InitialCapacity = 16;

    /// <summary>Initial caller-owned stack storage when supplied.</summary>
    private readonly Span<T> _initial;

    /// <summary>The owned array, rented only when used.</summary>
    private T[]? _array;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000LayerBuffer{T}"/> struct.</summary>
    /// <param name="initial">Initial caller-owned scratch.</param>
    internal Jpeg2000LayerBuffer(Span<T> initial) => _initial = initial;

    /// <summary>Gets the number of initialized items.</summary>
    internal int Count { readonly get; private set; }

    /// <summary>Gets the initialized items in insertion order.</summary>
    internal readonly Span<T> Items => Storage[..Count];

    /// <summary>Gets the current stack or pooled backing storage.</summary>
    private readonly Span<T> Storage => _array is null ? _initial : _array.AsSpan();

    /// <summary>Appends one initialized item.</summary>
    /// <param name="item">The item being appended.</param>
    /// <returns>The item's zero-based index.</returns>
    internal int Append(T item)
    {
        var offset = Count;
        EnsureCapacity((long)offset + 1)[offset] = item;
        Count = offset + 1;
        return offset;
    }

    /// <summary>Appends a contiguous initialized range.</summary>
    /// <param name="items">The records to copy.</param>
    internal void AppendRange(scoped ReadOnlySpan<T> items)
    {
        items.CopyTo(Tail(items.Length));
        Advance(items.Length);
    }

    /// <summary>Provides a writable uncommitted range after the initialized items.</summary>
    /// <param name="length">The number of writable items.</param>
    /// <returns>The range to fill before advancing.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Span<T> Tail(int length) => EnsureCapacity((long)Count + length).Slice(Count, length);

    /// <summary>Commits initialized items from the writable tail.</summary>
    /// <param name="length">The number of items written into the tail.</param>
    internal void Advance(int length) => Count += length;

    /// <summary>Reserves zero-initialized persistent state.</summary>
    /// <param name="length">The number of items to append.</param>
    /// <returns>The offset of the new slice.</returns>
    internal int ReserveCleared(int length)
    {
        var offset = Count;
        if (length != 0)
        {
            EnsureCapacity((long)offset + length).Slice(offset, length).Clear();
            Count = offset + length;
        }

        return offset;
    }

    /// <summary>Provides temporary storage without appending to the table.</summary>
    /// <param name="length">The scratch length.</param>
    /// <returns>The requested scratch slice.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Span<T> Scratch(int length) => EnsureCapacity(length)[..length];

    /// <summary>Reuses the backing array after all current items are no longer needed.</summary>
    internal void Reset() => Count = 0;

    /// <summary>Transfers the initialized items and any backing rental to the caller.</summary>
    /// <param name="rented">The array the caller must return, or null when using the initial span.</param>
    /// <returns>The initialized items.</returns>
    internal ReadOnlySpan<T> Detach(out T[]? rented)
    {
        var items = Items;
        rented = _array;
        _array = null;
        Count = 0;
        return items;
    }

    /// <summary>Returns the owned array to its pool.</summary>
    internal void Dispose()
    {
        if (_array is null)
        {
            return;
        }

        ArrayPool<T>.Shared.Return(_array);
        _array = null;
        Count = 0;
    }

    /// <summary>Rents enough storage for the requested length, preserving initialized records.</summary>
    /// <param name="required">The minimum capacity.</param>
    /// <returns>The owned storage.</returns>
    /// <exception cref="InvalidDataException">The table cannot fit in a managed array.</exception>
    private Span<T> EnsureCapacity(long required)
    {
        var current = Storage;
        if (required <= current.Length)
        {
            return current;
        }

        if (required > Array.MaxLength)
        {
            throw new InvalidDataException("The JPEG 2000 quality-layer workspace is too large.");
        }

        var previous = _array;
        var capacity = Math.Max(current.Length, InitialCapacity);
        var next = ArrayPool<T>.Shared.Rent((int)Math.Min(Array.MaxLength, Math.Max(required, (long)capacity + capacity)));
        current[..Count].CopyTo(next);
        if (previous is not null)
        {
            ArrayPool<T>.Shared.Return(previous);
        }

        _array = next;
        return next;
    }
}
