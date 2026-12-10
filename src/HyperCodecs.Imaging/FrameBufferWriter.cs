// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>Collects encoded bytes in arrays rented from the shared pool, doubling as it grows, and returns them when disposed.</summary>
[DebuggerDisplay("FrameBufferWriter {WrittenCount} bytes")]
public sealed class FrameBufferWriter : IBufferWriter<byte>, IDisposable
{
    /// <summary>The smallest array rented.</summary>
    private const int SmallestArray = 4096;

    /// <summary>The rented array, or <see langword="null"/> once disposed.</summary>
    private byte[]? _buffer;

    /// <summary>Initializes a new instance of the <see cref="FrameBufferWriter"/> class.</summary>
    /// <param name="expectedLength">The bytes expected, so the first array usually fits them all.</param>
    public FrameBufferWriter(int expectedLength) =>
        _buffer = ArrayPool<byte>.Shared.Rent(Math.Max(SmallestArray, expectedLength));

    /// <summary>Gets the bytes written so far.</summary>
    public int WrittenCount { get; private set; }

    /// <summary>Gets the bytes written so far.</summary>
    /// <exception cref="ObjectDisposedException">The writer was disposed.</exception>
    public ReadOnlyMemory<byte> WrittenMemory => Buffer().AsMemory(0, WrittenCount);

    /// <inheritdoc/>
    public void Advance(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, Buffer().Length - WrittenCount);
        WrittenCount += count;
    }

    /// <inheritdoc/>
    public Memory<byte> GetMemory(int sizeHint)
    {
        Grow(sizeHint);
        return Buffer().AsMemory(WrittenCount);
    }

    /// <inheritdoc/>
    public Span<byte> GetSpan(int sizeHint)
    {
        Grow(sizeHint);
        return Buffer().AsSpan(WrittenCount);
    }

    /// <summary>Starts again from no bytes, keeping the array.</summary>
    public void Clear() => WrittenCount = 0;

    /// <summary>Returns the array to the pool.</summary>
    public void Dispose()
    {
        // A writer belongs to one caller at a time, like any IBufferWriter, so disposing it needs no atomic exchange.
        var buffer = _buffer;
        _buffer = null;
        if (buffer is not null)
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Gets the array.</summary>
    /// <returns>The array.</returns>
    /// <exception cref="ObjectDisposedException">The writer was disposed.</exception>
    private byte[] Buffer()
    {
        var buffer = _buffer;
        ObjectDisposedException.ThrowIf(buffer is null, this);
        return buffer;
    }

    /// <summary>Makes room for at least a number of bytes past those written.</summary>
    /// <param name="sizeHint">The bytes wanted, or zero for any.</param>
    private void Grow(int sizeHint)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sizeHint);
        var buffer = Buffer();
        var wanted = WrittenCount + Math.Max(sizeHint, 1);
        if (wanted <= buffer.Length)
        {
            return;
        }

        var grown = ArrayPool<byte>.Shared.Rent((int)Math.Min(Array.MaxLength, Math.Max(wanted, (long)buffer.Length << 1)));
        buffer.AsSpan(0, WrittenCount).CopyTo(grown);
        _buffer = grown;
        ArrayPool<byte>.Shared.Return(buffer);
    }
}
