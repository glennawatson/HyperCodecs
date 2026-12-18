// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Xpm;

/// <summary>Keeps XPM colors in first-occurrence order and looks up their indices.</summary>
internal ref struct XpmColorMap
{
    /// <summary>The initial number of colors held in caller-provided stack scratch.</summary>
    internal const int InitialCapacity = 16;

    /// <summary>The number of words per entry including its share of the hash table.</summary>
    internal const int WordsPerColor = 3;

    /// <summary>The allocated color keys and hash indexes, in two contiguous regions.</summary>
    private Span<uint> _storage;

    /// <summary>The rented memory used after the initial stack capacity is exceeded.</summary>
    private uint[]? _rented;

    /// <summary>The number of colors that fit in the current storage.</summary>
    private int _capacity;

    /// <summary>Initializes a new instance of the <see cref="XpmColorMap"/> struct.</summary>
    /// <param name="storage">The initial color and hash slots.</param>
    internal XpmColorMap(Span<uint> storage)
    {
        _capacity = InitialCapacity;
        _storage = storage;
        storage[InitialCapacity..].Clear();
    }

    /// <summary>Gets the number of distinct colors.</summary>
    internal int Count { readonly get; private set; }

    /// <summary>Gets the color keys in the order assigned to XPM symbols.</summary>
    internal readonly ReadOnlySpan<uint> Colors => _storage[..Count];

    /// <summary>Gets the read-only lookup for the validated raster.</summary>
    internal readonly XpmColorLookup Lookup => new(Colors, _storage[_capacity..]);

    /// <summary>Adds a previously unseen color, assigning its symbol in display order.</summary>
    /// <param name="color">The canonical color key.</param>
    /// <param name="cancellationToken">Cancels rebuilding if the table must grow.</param>
    internal void Add(uint color, CancellationToken cancellationToken)
    {
        var slots = _storage[_capacity..];
        var slot = XpmColorLookup.FindSlot(color, _storage, slots);
        if (slots[slot] != 0)
        {
            return;
        }

        if (Count == _capacity)
        {
            Grow(cancellationToken);
            slots = _storage[_capacity..];
            slot = XpmColorLookup.FindSlot(color, _storage, slots);
        }

        _storage[Count] = color;
        Count++;
        slots[slot] = (uint)Count;
    }

    /// <summary>Returns scratch storage after encoding, including on cancellation.</summary>
    internal void Dispose()
    {
        if (_rented is null)
        {
            return;
        }

        ArrayPool<uint>.Shared.Return(_rented);
        _rented = null;
        _storage = default;
    }

    /// <summary>Reindexes a freshly sized table without changing the color order.</summary>
    /// <param name="colors">The populated color keys.</param>
    /// <param name="slots">The hash slots to clear and fill.</param>
    /// <param name="cancellationToken">Cancels between chunks of entries.</param>
    private static void Rebuild(ReadOnlySpan<uint> colors, Span<uint> slots, CancellationToken cancellationToken)
    {
        slots.Clear();
        for (var index = 0; index < colors.Length; index++)
        {
            if ((index & (XpmEncoderPalette.ChunkPixels - 1)) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            slots[XpmColorLookup.FindSlot(colors[index], colors, slots)] = (uint)index + 1;
        }
    }

    /// <summary>Doubles capacity while preserving first-occurrence order and leaving at least half the slots empty.</summary>
    /// <param name="cancellationToken">Cancels rebuilding while the old storage is intact.</param>
    private void Grow(CancellationToken cancellationToken)
    {
        var capacity = _capacity << 1;
        var length = capacity * WordsPerColor;
        var rented = ArrayPool<uint>.Shared.Rent(length);
        var storage = rented.AsSpan(0, length);
        try
        {
            Colors.CopyTo(storage);
            Rebuild(storage[..Count], storage[capacity..], cancellationToken);
        }
        catch
        {
            ArrayPool<uint>.Shared.Return(rented);
            throw;
        }

        Dispose();
        _storage = storage;
        _rented = rented;
        _capacity = capacity;
    }
}
