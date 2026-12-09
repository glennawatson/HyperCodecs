// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Containers;

/// <summary>A growing list of packet index entries kept in arrays from the shared pool, so opening files one after another reuses the same storage.</summary>
/// <typeparam name="T">The container's packet index entry.</typeparam>
internal ref struct ContainerPacketBuffer<T>
{
    /// <summary>The entries rented first: room for about ten seconds of 30 frame-a-second video with its sound.</summary>
    private const int InitialCapacity = 1_024;

    /// <summary>Initializes a new instance of the <see cref="ContainerPacketBuffer{T}"/> struct with a rented array.</summary>
    public ContainerPacketBuffer() => Items = ArrayPool<T>.Shared.Rent(InitialCapacity);

    /// <summary>Gets the rented array; entries past <see cref="Count"/> are unused.</summary>
    internal T[] Items { get; private set; }

    /// <summary>Gets the entries in use.</summary>
    internal int Count { get; private set; }

    /// <summary>Gets the entries in use as a span.</summary>
    internal readonly Span<T> Used => Items.AsSpan(0, Count);

    /// <summary>Adds an entry, renting a larger array when the current one is full.</summary>
    /// <param name="packet">The entry.</param>
    internal void Add(in T packet)
    {
        if (Count == Items.Length)
        {
            var larger = ArrayPool<T>.Shared.Rent(Items.Length << 1);
            Items.AsSpan().CopyTo(larger);
            ArrayPool<T>.Shared.Return(Items);
            Items = larger;
        }

        Items[Count] = packet;
        Count++;
    }

    /// <summary>Drops the entries from an index on, so a reader can take back what it added for a stream it gives up on.</summary>
    /// <param name="count">The entries to keep.</param>
    internal void RemoveFrom(int count) => Count = count;

    /// <summary>Gives the array back to the pool.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal readonly void Return() => ArrayPool<T>.Shared.Return(Items);
}
