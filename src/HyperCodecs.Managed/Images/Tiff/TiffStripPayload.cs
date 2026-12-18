// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Tiff;

/// <summary>Adapts pooled strips to the zlib byte writer and asynchronous output.</summary>
internal sealed class TiffStripPayload : IBufferWriter<byte>, IDisposable
{
    /// <summary>The operation-owned compressed bytes.</summary>
    private TiffStripBuffer _buffer;

    /// <summary>Gets the storage shared with synchronous strip writers.</summary>
    internal ref TiffStripBuffer Buffer => ref _buffer;

    /// <summary>Gets the total number of staged bytes.</summary>
    internal long Length => _buffer.Length;

    /// <summary>Copies the staged bytes to a forward-only writer.</summary>
    /// <param name="destination">The final TIFF writer.</param>
    /// <param name="cancellationToken">Cancels copying between chunks.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void CopyTo(IBufferWriter<byte> destination, CancellationToken cancellationToken) => _buffer.CopyTo(destination, cancellationToken);

    /// <summary>Drains committed bytes without releasing the active compression chunk.</summary>
    /// <param name="destination">The seekable TIFF stream.</param>
    /// <param name="cancellationToken">Cancels writing the pending chunks.</param>
    /// <returns>The pending writes.</returns>
    internal async ValueTask DrainAsync(Stream destination, CancellationToken cancellationToken)
    {
        for (var index = 0; index < _buffer.CompletedCount; index++)
        {
            await destination.WriteAsync(_buffer.GetCompleted(index), cancellationToken).ConfigureAwait(false);
        }

        if (!_buffer.Tail.IsEmpty)
        {
            await destination.WriteAsync(_buffer.Tail, cancellationToken).ConfigureAwait(false);
        }

        _buffer.Reset();
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void IBufferWriter<byte>.Advance(int count) => _buffer.Advance(count);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    Memory<byte> IBufferWriter<byte>.GetMemory(int sizeHint) => _buffer.GetMemory(sizeHint);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    Span<byte> IBufferWriter<byte>.GetSpan(int sizeHint) => _buffer.GetSpan(sizeHint);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void IDisposable.Dispose() => _buffer.Dispose();
}
