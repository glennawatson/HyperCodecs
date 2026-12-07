// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Indexes page-owned segment data without allocating for a small number of segments.</summary>
/// <typeparam name="T">The descriptor or decoded data indexed by segment number.</typeparam>
internal ref struct SymbolSegmentIndex<T>
{
    /// <summary>The number of entries kept with the page state without renting.</summary>
    private const int InlineCapacity = 4;

    /// <summary>The first overflow capacity, initialized only on the fifth insertion.</summary>
    private const int InitialCapacity = 16;

    /// <summary>The largest power-of-two capacity representable as a positive integer.</summary>
    private const int MaximumCapacity = 1 << 30;

    /// <summary>The minimum number of slots per occupied entry.</summary>
    private const int SlotsPerEntry = 2;

    /// <summary>The entries stored with the page state.</summary>
    private InlineEntries _entries;

    /// <summary>The pooled open-addressed table for pages with many segments.</summary>
    private SymbolSegmentIndexEntry<T>[]? _slots;

    /// <summary>The number of slots in use, excluding any extra capacity from the pool.</summary>
    private int _capacity;

    /// <summary>The number of occupied overflow slots.</summary>
    private int _overflowCount;

    /// <summary>Gets the number of inline entries.</summary>
    internal int InlineCount { readonly get; private set; }

    /// <summary>Gets the overflow slots, including gaps between occupied entries.</summary>
    internal readonly ReadOnlySpan<SymbolSegmentIndexEntry<T>> Overflow => _slots.AsSpan(0, _capacity);

    /// <summary>Returns the value of an inline entry by its position.</summary>
    /// <param name="index">The position of a live inline entry.</param>
    /// <returns>The stored value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal readonly T GetInlineValue(int index) => _entries[index].Value;

    /// <summary>Stores a value for a segment number unless that number is already present.</summary>
    /// <param name="number">The segment number.</param>
    /// <param name="value">The data associated with the segment number.</param>
    /// <returns>Whether the segment was added.</returns>
    internal bool TryAdd(uint number, in T value)
    {
        if (FindInline(number) >= 0)
        {
            return false;
        }

        if (InlineCount == InlineCapacity)
        {
            return TryAddOverflow(number, value);
        }

        _entries[InlineCount] = new(number, value, Occupied: true);
        InlineCount++;
        return true;
    }

    /// <summary>Looks up a segment by number.</summary>
    /// <param name="number">The segment number.</param>
    /// <param name="value">The data stored for the segment, when found.</param>
    /// <returns>Whether the segment exists.</returns>
    internal readonly bool TryGetValue(uint number, [MaybeNullWhen(false)] out T value)
    {
        var index = FindInline(number);
        if (index >= 0)
        {
            value = _entries[index].Value;
            return true;
        }

        if (_slots is not null)
        {
            ref readonly SymbolSegmentIndexEntry<T> entry = ref _slots[FindSlot(Overflow, number)];
            if (entry.Occupied)
            {
                value = entry.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    /// <summary>Returns the overflow storage and clears page references.</summary>
    internal void Release()
    {
        if (_slots is { } slots)
        {
            ArrayPool<SymbolSegmentIndexEntry<T>>.Shared.Return(slots, RuntimeHelpers.IsReferenceOrContainsReferences<SymbolSegmentIndexEntry<T>>());
        }

        this = default;
    }

    /// <summary>Finds the matching slot or the first available slot in a nonempty hash table.</summary>
    /// <param name="slots">A power-of-two number of slots with at least one vacancy.</param>
    /// <param name="number">The segment number being looked up.</param>
    /// <returns>The location of the exact match or the vacant slot.</returns>
    private static int FindSlot(ReadOnlySpan<SymbolSegmentIndexEntry<T>> slots, uint number)
    {
        var mask = slots.Length - 1;
        var index = HashCode.Combine(number) & mask;
        while (slots[index].Occupied && slots[index].Number != number)
        {
            index = (index + 1) & mask;
        }

        return index;
    }

    /// <summary>Finds a segment in the small inline index.</summary>
    /// <param name="number">The segment number.</param>
    /// <returns>The matching position, or -1.</returns>
    private readonly int FindInline(uint number)
    {
        for (var index = 0; index < InlineCount; index++)
        {
            if (_entries[index].Number == number)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Inserts a segment number into the pooled table.</summary>
    /// <param name="number">The segment number.</param>
    /// <param name="value">The data associated with the segment number.</param>
    /// <returns>Whether the segment was added.</returns>
    private bool TryAddOverflow(uint number, in T value)
    {
        if (_slots is null)
        {
            Grow();
        }

        var slots = _slots.AsSpan(0, _capacity);
        var index = FindSlot(slots, number);
        if (slots[index].Occupied)
        {
            return false;
        }

        if (_overflowCount == _capacity / SlotsPerEntry)
        {
            Grow();
            slots = _slots.AsSpan(0, _capacity);
            index = FindSlot(slots, number);
        }

        slots[index] = new(number, value, Occupied: true);
        _overflowCount++;
        return true;
    }

    /// <summary>Expands the pooled table before it becomes more than half full.</summary>
    /// <exception cref="InvalidDataException">The index capacity cannot be represented.</exception>
    private void Grow()
    {
        if (_capacity == MaximumCapacity)
        {
            throw new InvalidDataException("The JBIG2 segment index is too large.");
        }

        const int Growth = 2;
        var capacity = _capacity == 0 ? InitialCapacity : _capacity * Growth;
        var next = ArrayPool<SymbolSegmentIndexEntry<T>>.Shared.Rent(capacity);
        var target = next.AsSpan(0, capacity);
        target.Clear();
        if (_slots is { } slots)
        {
            foreach (ref readonly SymbolSegmentIndexEntry<T> entry in Overflow)
            {
                if (entry.Occupied)
                {
                    target[FindSlot(target, entry.Number)] = entry;
                }
            }

            ArrayPool<SymbolSegmentIndexEntry<T>>.Shared.Return(slots, RuntimeHelpers.IsReferenceOrContainsReferences<SymbolSegmentIndexEntry<T>>());
        }

        _slots = next;
        _capacity = capacity;
    }

    /// <summary>The inline entries of the page index.</summary>
    [InlineArray(InlineCapacity)]
    private struct InlineEntries
    {
        /// <summary>The first element of the inline storage.</summary>
        private SymbolSegmentIndexEntry<T> _first;
    }
}
