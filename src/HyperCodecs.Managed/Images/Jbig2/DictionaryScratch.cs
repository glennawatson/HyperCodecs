// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Owns reusable scratch for building a dictionary or scanning one height class.</summary>
/// <typeparam name="T">The stored value.</typeparam>
/// <param name="initial">Optional caller-provided storage.</param>
internal ref struct DictionaryScratch<T>(Span<T> initial)
{
    /// <summary>The active caller storage or rental.</summary>
    private Span<T> _buffer = initial;

    /// <summary>The rental, when caller-provided storage is absent or no longer sufficient.</summary>
    private T[]? _rental;

    /// <summary>Gets the number of initialized entries.</summary>
    internal int Count { readonly get; private set; }

    /// <summary>Gets the live entries in insertion order.</summary>
    internal readonly ReadOnlySpan<T> Values => _buffer[..Count];

    /// <summary>Gets the live entries for sorting in place.</summary>
    internal readonly Span<T> Written => _buffer[..Count];

    /// <summary>Appends one entry to the scratch storage.</summary>
    /// <param name="value">The entry to store.</param>
    internal void Add(T value)
    {
        EnsureCapacity(1);
        _buffer[Count] = value;
        Count++;
    }

    /// <summary>Appends several entries in order.</summary>
    /// <param name="values">The entries to store.</param>
    internal void AddRange(scoped ReadOnlySpan<T> values)
    {
        EnsureCapacity(values.Length);
        values.CopyTo(_buffer[Count..]);
        Count += values.Length;
    }

    /// <summary>Clears the live entries while retaining scratch capacity.</summary>
    internal void Clear()
    {
        if (RuntimeHelpers.IsReferenceOrContainsReferences<T>())
        {
            _buffer[..Count].Clear();
        }

        Count = 0;
    }

    /// <summary>Clears caller-provided references and returns rented storage.</summary>
    internal void Release()
    {
        if (_rental is { } rental)
        {
            ArrayPool<T>.Shared.Return(rental, RuntimeHelpers.IsReferenceOrContainsReferences<T>());
        }
        else
        {
            Clear();
        }

        this = default;
    }

    /// <summary>Grows the scratch storage only when the existing capacity cannot hold the append.</summary>
    /// <param name="additional">The number of entries to append.</param>
    /// <exception cref="InvalidDataException">The count cannot fit in one array.</exception>
    private void EnsureCapacity(int additional)
    {
        if (additional <= _buffer.Length - Count)
        {
            return;
        }

        var required = (long)Count + additional;
        if (required > Array.MaxLength)
        {
            throw new InvalidDataException("The JBIG2 dictionary does not fit in one buffer.");
        }

        const int Growth = 2;
        var capacity = (int)Math.Min(Array.MaxLength, Math.Max(required, (long)_buffer.Length * Growth));
        var next = ArrayPool<T>.Shared.Rent(capacity);
        Values.CopyTo(next);
        if (_rental is { } rental)
        {
            ArrayPool<T>.Shared.Return(rental, RuntimeHelpers.IsReferenceOrContainsReferences<T>());
        }
        else if (RuntimeHelpers.IsReferenceOrContainsReferences<T>())
        {
            _buffer[..Count].Clear();
        }

        _rental = next;
        _buffer = next;
    }
}
