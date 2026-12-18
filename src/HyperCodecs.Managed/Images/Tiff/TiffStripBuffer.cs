// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Tiff;

/// <summary>Stages compressed bytes in pooled chunks until strip lengths are known.</summary>
internal record struct TiffStripBuffer : IDisposable
{
    /// <summary>The initial capacity for small images.</summary>
    private const int FirstChunkBytes = 4_096;

    /// <summary>The capacity of subsequent chunks.</summary>
    private const int ChunkBytes = 65_536;

    /// <summary>The first requested capacity of the completed-chunk table.</summary>
    private const int InitialChunkCount = 4;

    /// <summary>The committed chunks before the active chunk.</summary>
    private Chunk[]? _completed;

    /// <summary>The number of occupied slots in the completed-chunk table.</summary>
    private int _count;

    /// <summary>The active pooled chunk; an empty array marks a disposed store.</summary>
    private byte[]? _current;

    /// <summary>The committed bytes in the active chunk.</summary>
    private int _used;

    /// <summary>Gets the total number of staged bytes.</summary>
    internal long Length { get; private set; }

    /// <summary>Gets how many chunks precede the active chunk.</summary>
    internal readonly int CompletedCount => _count;

    /// <summary>Gets the committed bytes in the active chunk.</summary>
    internal readonly ReadOnlyMemory<byte> Tail => _current.AsMemory(0, _used);

    /// <summary>Returns all pooled storage.</summary>
    public void Dispose()
    {
        ReturnCompleted();
        if (_completed is not null)
        {
            ArrayPool<Chunk>.Shared.Return(_completed, clearArray: true);
            _completed = null;
        }

        if (_current is { Length: > 0 })
        {
            ArrayPool<byte>.Shared.Return(_current);
        }

        _current = [];
        _used = 0;
        Length = 0;
    }

    /// <summary>Appends zero padding before the next aligned strip.</summary>
    /// <param name="count">The number of padding bytes.</param>
    internal void Pad(int count)
    {
        if (count == 0)
        {
            return;
        }

        GetSpan(count)[..count].Clear();
        Advance(count);
    }

    /// <summary>Copies the staged bytes without flattening the chunks.</summary>
    /// <param name="destination">The final writer.</param>
    /// <param name="cancellationToken">Cancels between writes.</param>
    internal readonly void CopyTo(IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        foreach (var chunk in _completed.AsSpan(0, _count))
        {
            ImageBufferWrites.Write(chunk.Data.AsSpan(0, chunk.Used), destination, ChunkBytes, cancellationToken);
        }

        ImageBufferWrites.Write(_current.AsSpan(0, _used), destination, ChunkBytes, cancellationToken);
    }

    /// <summary>Writes staged chunks without transferring ownership or resetting the buffer.</summary>
    /// <param name="destination">The output positioned at the next segment.</param>
    /// <param name="cancellationToken">Cancels pending chunk writes.</param>
    /// <returns>The pending writes.</returns>
    internal readonly async ValueTask WriteToStreamAsync(Stream destination, CancellationToken cancellationToken)
    {
        for (var index = 0; index < CompletedCount; index++)
        {
            await destination.WriteAsync(GetCompleted(index), cancellationToken).ConfigureAwait(false);
        }

        var tail = Tail;
        if (!tail.IsEmpty)
        {
            await destination.WriteAsync(tail, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Gets the committed bytes of a completed chunk.</summary>
    /// <param name="index">The chunk's zero-based index.</param>
    /// <returns>The bytes to emit to the destination.</returns>
    internal readonly ReadOnlyMemory<byte> GetCompleted(int index)
    {
        var chunk = _completed.AsSpan()[index];
        return chunk.Data.AsMemory(0, chunk.Used);
    }

    /// <summary>Discards committed bytes while retaining the active rental.</summary>
    internal void Reset()
    {
        ReturnCompleted();
        _used = 0;
        Length = 0;
    }

    /// <summary>Commits the bytes written to the current chunk.</summary>
    /// <param name="count">The number of bytes to commit.</param>
    internal void Advance(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, (_current?.Length ?? 0) - _used);
        _used += count;
        Length += count;
    }

    /// <summary>Reserves contiguous memory in the active chunk.</summary>
    /// <param name="sizeHint">The minimum number of writable bytes.</param>
    /// <returns>The uncommitted memory after the last write.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Memory<byte> GetMemory(int sizeHint) => Reserve(sizeHint).AsMemory(_used);

    /// <summary>Reserves a contiguous span in the active chunk.</summary>
    /// <param name="sizeHint">The minimum number of writable bytes.</param>
    /// <returns>The uncommitted span after the last write.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Span<byte> GetSpan(int sizeHint) => Reserve(sizeHint).AsSpan(_used);

    /// <summary>Returns completed chunks after output or when the operation ends.</summary>
    private void ReturnCompleted()
    {
        var completed = _completed.AsSpan(0, _count);
        foreach (var chunk in completed)
        {
            ArrayPool<byte>.Shared.Return(chunk.Data);
        }

        completed.Clear();
        _count = 0;
    }

    /// <summary>Finds a contiguous tail without copying any already compressed bytes.</summary>
    /// <param name="sizeHint">The required space in the active chunk.</param>
    /// <returns>The chunk with enough space.</returns>
    private byte[] Reserve(int sizeHint)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sizeHint);
        var current = _current;
        ObjectDisposedException.ThrowIf(current is { Length: 0 }, typeof(TiffStripBuffer));
        var size = Math.Max(sizeHint, 1);
        if (current is not null && size <= current.Length - _used)
        {
            return current;
        }

        if (current is not null)
        {
            AddCompleted(new(current, _used));
            _current = null;
        }

        _current = ArrayPool<byte>.Shared.Rent(Math.Max(size, current is null ? FirstChunkBytes : ChunkBytes));
        _used = 0;
        return _current;
    }

    /// <summary>Appends a chunk without allocating a list for each image.</summary>
    /// <param name="chunk">The completed chunk.</param>
    private void AddCompleted(Chunk chunk)
    {
        var table = _completed ??= ArrayPool<Chunk>.Shared.Rent(InitialChunkCount);
        if (_count == table.Length)
        {
            var next = ArrayPool<Chunk>.Shared.Rent(checked(table.Length + table.Length));
            table.AsSpan().CopyTo(next);
            _completed = next;
            ArrayPool<Chunk>.Shared.Return(table, clearArray: true);
            table = next;
        }

        table[_count] = chunk;
        _count++;
    }

    /// <summary>A filled portion of a rented byte array.</summary>
    /// <param name="Data">The rented array.</param>
    /// <param name="Used">The committed bytes.</param>
    private readonly record struct Chunk(byte[] Data, int Used);
}
