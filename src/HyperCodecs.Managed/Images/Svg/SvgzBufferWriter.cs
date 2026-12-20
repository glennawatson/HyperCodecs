// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.IO.Compression;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Svg;

/// <summary>Feeds bounded blocks of SVG markup into a gzip stream.</summary>
/// <param name="stream">The gzip compressor.</param>
/// <param name="cancellationToken">Cancels markup writes.</param>
internal sealed class SvgzBufferWriter(GZipStream stream, CancellationToken cancellationToken) : IBufferWriter<byte>, IDisposable
{
    /// <summary>The pooled block used while serializing the markup.</summary>
    private byte[] _buffer = [];

    /// <inheritdoc/>
    public void Dispose()
    {
        var buffer = _buffer;
        _buffer = [];
        ReturnBuffer(buffer);
    }

    /// <inheritdoc/>
    void IBufferWriter<byte>.Advance(int count)
    {
        cancellationToken.ThrowIfCancellationRequested();
        stream.Write(_buffer.AsSpan(0, count));
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    Memory<byte> IBufferWriter<byte>.GetMemory(int sizeHint) => GetBuffer(sizeHint);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    Span<byte> IBufferWriter<byte>.GetSpan(int sizeHint) => GetBuffer(sizeHint).Span;

    /// <summary>Returns a block rented from the pool, if any.</summary>
    /// <param name="buffer">The block.</param>
    private static void ReturnBuffer(byte[] buffer)
    {
        if (buffer.Length == 0)
        {
            return;
        }

        ArrayPool<byte>.Shared.Return(buffer);
    }

    /// <summary>Returns a block large enough for the next write.</summary>
    /// <param name="sizeHint">The minimum available byte count.</param>
    /// <returns>The reusable markup buffer.</returns>
    private Memory<byte> GetBuffer(int sizeHint)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sizeHint);
        var length = Math.Max(1, sizeHint);
        if (_buffer.Length >= length)
        {
            return _buffer;
        }

        var previous = _buffer;
        _buffer = ArrayPool<byte>.Shared.Rent(length);
        ReturnBuffer(previous);
        return _buffer;
    }
}
