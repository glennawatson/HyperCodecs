// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images;

/// <summary>Lends a fax encoder access to its caller's pooled payload.</summary>
internal readonly ref struct FaxPayloadWriter : IBufferWriter<byte>
{
    /// <summary>The storage owned by the encode operation.</summary>
    private readonly ref FaxPayloadStorage _storage;

    /// <summary>Initializes a new instance of the <see cref="FaxPayloadWriter"/> struct.</summary>
    /// <param name="storage">The caller-owned payload storage.</param>
    internal FaxPayloadWriter(ref FaxPayloadStorage storage) => _storage = ref storage;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void IBufferWriter<byte>.Advance(int count) => _storage.Advance(count);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    Memory<byte> IBufferWriter<byte>.GetMemory(int sizeHint) => _storage.GetMemory(sizeHint);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    Span<byte> IBufferWriter<byte>.GetSpan(int sizeHint) => _storage.GetSpan(sizeHint);
}
