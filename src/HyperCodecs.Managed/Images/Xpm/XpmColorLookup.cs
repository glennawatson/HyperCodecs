// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Xpm;

/// <summary>A read-only view of the color keys and their XPM symbol indexes.</summary>
/// <param name="colors">Canonical color keys in index order.</param>
/// <param name="slots">The hash table with positive, one-based indexes.</param>
internal readonly ref struct XpmColorLookup(ReadOnlySpan<uint> colors, ReadOnlySpan<uint> slots)
{
    /// <summary>The number of bits in a packed color word.</summary>
    private const int WordBits = 32;

    /// <summary>The width of the two color groups mixed before multiplying the hash.</summary>
    private const int HalfWordBits = WordBits / 2;

    /// <summary>A multiplier that distributes packed colors across the power-of-two slots.</summary>
    private const uint HashMultiplier = 0x9E3779B1;

    /// <summary>The ordered canonical keys.</summary>
    private readonly ReadOnlySpan<uint> _colors = colors;

    /// <summary>The hash table for the ordered keys.</summary>
    private readonly ReadOnlySpan<uint> _slots = slots;

    /// <summary>Gets the number of color keys.</summary>
    internal int Count => _colors.Length;

    /// <summary>Locates the slot holding the color or the first available slot.</summary>
    /// <param name="color">The packed key.</param>
    /// <param name="colors">The ordered color keys.</param>
    /// <param name="slots">The hash table, with one-based indexes and zero for empty slots.</param>
    /// <returns>The slot in the current table.</returns>
    internal static int FindSlot(uint color, ReadOnlySpan<uint> colors, ReadOnlySpan<uint> slots)
    {
        var hash = unchecked((color ^ (color >> HalfWordBits)) * HashMultiplier);
        var shift = WordBits - BitOperations.Log2((uint)slots.Length);
        var slot = (int)(hash >> shift);
        while (slots[slot] != 0 && colors[(int)slots[slot] - 1] != color)
        {
            slot = (slot + 1) & (slots.Length - 1);
        }

        return slot;
    }

    /// <summary>Finds the index of a color in the validated raster.</summary>
    /// <param name="color">The canonical color key.</param>
    /// <returns>The zero-based symbol index.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int GetIndex(uint color) => (int)_slots[FindSlot(color, _colors, _slots)] - 1;
}
