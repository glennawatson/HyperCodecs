// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Video.Av1;

/// <summary>Owns reference luma and shares one stored picture between all slots that refer to it.</summary>
internal sealed class Av1ReferenceState
{
    /// <summary>The AV1 reference slot count.</summary>
    internal const int Count = 1 << Av1InterFrame.SlotBits;

    /// <summary>The slots selected by a displayed key picture.</summary>
    internal const int RefreshAll = (1 << Count) - 1;

    /// <summary>The number of luma samples in each picture.</summary>
    private readonly int _area;

    /// <summary>The live references, which can share a buffer.</summary>
    private readonly Av1ReferencePicture[] _slots = new Av1ReferencePicture[Count];

    /// <summary>Eight reference buffers and one spare, each allocated on first use.</summary>
    private readonly byte[]?[] _buffers = new byte[Count + 1][];

    /// <summary>Initializes a new instance of the <see cref="Av1ReferenceState"/> class.</summary>
    /// <param name="area">The number of luma samples in one frame.</param>
    internal Av1ReferenceState(int area) => _area = area;

    /// <summary>Gets the current metadata in reference-slot order.</summary>
    internal ReadOnlySpan<Av1ReferencePicture> Slots => _slots;

    /// <summary>Forgets live references without releasing reusable storage.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Reset() => _slots.AsSpan().Clear();

    /// <summary>Forgets live references and releases their luma arrays.</summary>
    internal void Release()
    {
        Reset();
        _buffers.AsSpan().Clear();
    }

    /// <summary>Finds storage that can be overwritten without changing any live reference.</summary>
    /// <returns>The one-based buffer address.</returns>
    internal int FindSpare()
    {
        var used = 0;
        foreach (var slot in _slots)
        {
            used |= 1 << slot.Buffer;
        }

        return BitOperations.TrailingZeroCount(~(used | 1));
    }

    /// <summary>Gets a writable buffer owned by this decoder.</summary>
    /// <param name="buffer">The one-based address of a spare buffer.</param>
    /// <returns>The luma storage.</returns>
    internal Span<byte> Rent(int buffer) => _buffers[buffer - 1] ??= GC.AllocateUninitializedArray<byte>(_area);

    /// <summary>Reads a validated stored reference without copying its pixels.</summary>
    /// <param name="slot">The decoded reference slot number.</param>
    /// <returns>The referenced luma plane.</returns>
    /// <exception cref="InvalidDataException">The reference slot is empty.</exception>
    internal ReadOnlySpan<byte> Read(int slot)
    {
        var address = _slots[slot].Buffer;
        return address == 0 ? throw new InvalidDataException("AV1 reference slot is empty.") : _buffers[address - 1];
    }

    /// <summary>Assigns each slot selected by a successfully decoded frame.</summary>
    /// <param name="mask">The refresh-frame-flags bit mask.</param>
    /// <param name="picture">The stored picture and its headers.</param>
    internal void Refresh(int mask, Av1ReferencePicture picture)
    {
        while (mask != 0)
        {
            _slots[BitOperations.TrailingZeroCount(mask)] = picture;
            mask &= mask - 1;
        }
    }
}
