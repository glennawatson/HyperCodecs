// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Tiff;

/// <summary>Lends a synchronous codec access to the caller's pooled TIFF segment buffer.</summary>
internal readonly ref struct TiffStripBufferWriter : IBufferWriter<byte>
{
    /// <summary>The operation's chunk store.</summary>
    private readonly ref TiffStripBuffer _buffer;

    /// <summary>Initializes a new instance of the <see cref="TiffStripBufferWriter"/> struct.</summary>
    /// <param name="buffer">The chunk store owned by the TIFF writer.</param>
    internal TiffStripBufferWriter(ref TiffStripBuffer buffer) => _buffer = ref buffer;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void IBufferWriter<byte>.Advance(int count) => _buffer.Advance(count);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    Memory<byte> IBufferWriter<byte>.GetMemory(int sizeHint) => _buffer.GetMemory(sizeHint);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    Span<byte> IBufferWriter<byte>.GetSpan(int sizeHint) => _buffer.GetSpan(sizeHint);
}
