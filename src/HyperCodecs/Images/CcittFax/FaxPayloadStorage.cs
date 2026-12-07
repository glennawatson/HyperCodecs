// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images;

/// <summary>Stores the compressed fax bytes until a container can write their length.</summary>
internal record struct FaxPayloadStorage
{
    /// <summary>The first requested rental size, in bytes.</summary>
    private readonly int _initialCapacity;

    /// <summary>The lazily rented storage, or null after release.</summary>
    private byte[]? _buffer;

    /// <summary>The number of bytes committed by the fax encoder.</summary>
    private int _written;

    /// <summary>Initializes a new instance of the <see cref="FaxPayloadStorage"/> struct.</summary>
    /// <param name="initialCapacity">The first requested rental size, in bytes.</param>
    internal FaxPayloadStorage(int initialCapacity)
    {
        _initialCapacity = initialCapacity;
        _buffer = [];
    }

    /// <summary>Gets the complete coded payload until the buffer is reset or released.</summary>
    internal readonly ReadOnlySpan<byte> WrittenSpan => _buffer.AsSpan(0, _written);

    /// <summary>Discards one payload without releasing the rented storage.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Reset() => _written = 0;

    /// <summary>Commits bytes written into the available suffix.</summary>
    /// <param name="count">The number of newly committed bytes.</param>
    internal void Advance(int count)
    {
        var buffer = RequireBuffer();
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, buffer.Length - _written);
        _written += count;
    }

    /// <summary>Reserves writable memory for the next coded bytes.</summary>
    /// <param name="sizeHint">The minimum available bytes.</param>
    /// <returns>The writable unused suffix.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Memory<byte> GetMemory(int sizeHint) => EnsureCapacity(sizeHint).AsMemory(_written);

    /// <summary>Reserves a writable span for the next coded bytes.</summary>
    /// <param name="sizeHint">The minimum available bytes.</param>
    /// <returns>The writable unused suffix.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Span<byte> GetSpan(int sizeHint) => EnsureCapacity(sizeHint).AsSpan(_written);

    /// <summary>Returns the rental and prevents further writes.</summary>
    internal void Release()
    {
        var buffer = _buffer;
        _buffer = null;
        _written = 0;
        if (buffer is { Length: > 0 })
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Reserves contiguous space without losing committed bytes.</summary>
    /// <param name="sizeHint">The minimum number of additional writable bytes.</param>
    /// <returns>The current storage, including bytes already written.</returns>
    /// <exception cref="InvalidOperationException">The payload no longer fits in an array.</exception>
    private byte[] EnsureCapacity(int sizeHint)
    {
        var buffer = RequireBuffer();
        ArgumentOutOfRangeException.ThrowIfNegative(sizeHint);
        var additional = Math.Max(sizeHint, 1);
        if (additional <= buffer.Length - _written)
        {
            return buffer;
        }

        var minimum = (long)_written + additional;
        if (minimum > Array.MaxLength)
        {
            throw new InvalidOperationException("The coded fax payload is too large to buffer.");
        }

        var grown = Math.Min((long)buffer.Length + buffer.Length, Array.MaxLength);
        var replacement = ArrayPool<byte>.Shared.Rent((int)Math.Max(minimum, Math.Max(grown, _initialCapacity)));
        buffer.AsSpan(0, _written).CopyTo(replacement);
        _buffer = replacement;
        if (buffer.Length != 0)
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return replacement;
    }

    /// <summary>Gets the live pooled storage.</summary>
    /// <returns>The buffer owned by the operation.</returns>
    private readonly byte[] RequireBuffer()
    {
        var buffer = _buffer;
        ObjectDisposedException.ThrowIf(buffer is null, typeof(FaxPayloadStorage));
        return buffer;
    }
}
