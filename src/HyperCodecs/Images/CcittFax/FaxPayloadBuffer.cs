// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images;

/// <summary>Owns a reusable fax payload for callers that need an interface writer.</summary>
internal sealed class FaxPayloadBuffer : IBufferWriter<byte>, IDisposable
{
    /// <summary>The default initial rental, small enough for short rows and strips.</summary>
    private const int DefaultCapacity = 4_096;

    /// <summary>The rented bytes retained across writes.</summary>
    private FaxPayloadStorage _storage;

    /// <summary>Initializes a new instance of the <see cref="FaxPayloadBuffer"/> class.</summary>
    internal FaxPayloadBuffer()
        : this(DefaultCapacity)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="FaxPayloadBuffer"/> class.</summary>
    /// <param name="capacity">The initial rental size, in bytes.</param>
    internal FaxPayloadBuffer(int capacity) => _storage = new(capacity);

    /// <summary>Gets the complete coded payload until the buffer is reset or disposed.</summary>
    internal ReadOnlySpan<byte> WrittenSpan => _storage.WrittenSpan;

    /// <summary>Discards one payload without releasing the rented storage.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Reset() => _storage.Reset();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void IBufferWriter<byte>.Advance(int count) => _storage.Advance(count);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    Memory<byte> IBufferWriter<byte>.GetMemory(int sizeHint) => _storage.GetMemory(sizeHint);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    Span<byte> IBufferWriter<byte>.GetSpan(int sizeHint) => _storage.GetSpan(sizeHint);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void IDisposable.Dispose() => _storage.Release();
}
