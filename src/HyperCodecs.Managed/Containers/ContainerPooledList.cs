// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Diagnostics;

namespace HyperCodecs.Containers;

/// <summary>A growing list of index entries in a pooled array, which its owner gives back when it is done with the entries.</summary>
/// <typeparam name="T">The entry type.</typeparam>
[DebuggerDisplay("ContainerPooledList: {Count} entries")]
internal sealed class ContainerPooledList<T>
{
    /// <summary>The entries the array holds at first.</summary>
    private const int InitialCapacity = 64;

    /// <summary>How many times bigger the array becomes when it is full.</summary>
    private const int GrowthFactor = 2;

    /// <summary>The rented array; entries past <see cref="Count"/> are unused.</summary>
    private T[] _items = ArrayPool<T>.Shared.Rent(InitialCapacity);

    /// <summary>Gets the entries in use.</summary>
    internal int Count { get; private set; }

    /// <summary>Gets the entries in use.</summary>
    internal ReadOnlySpan<T> Items => _items.AsSpan(0, Count);

    /// <summary>Adds an entry, renting a larger array when the current one is full.</summary>
    /// <param name="item">The entry.</param>
    internal void Add(in T item)
    {
        if (Count == _items.Length)
        {
            var larger = ArrayPool<T>.Shared.Rent(Math.Max(InitialCapacity, _items.Length * GrowthFactor));
            _items.AsSpan(0, Count).CopyTo(larger);
            ArrayPool<T>.Shared.Return(_items);
            _items = larger;
        }

        _items[Count] = item;
        Count++;
    }

    /// <summary>Gives the array back to the pool and empties the list; calling it again does nothing.</summary>
    internal void Return()
    {
        var items = _items;
        _items = [];
        Count = 0;
        if (items.Length != 0)
        {
            ArrayPool<T>.Shared.Return(items);
        }
    }
}
