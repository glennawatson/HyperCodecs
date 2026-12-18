// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using HyperCodecs.Checksums;

namespace HyperCodecs.Images.Png;

/// <summary>Writes the length, type and cyclic redundancy check defined by PNG (2003) sections 5.3 to 5.5.</summary>
internal static class PngEncodedChunk
{
    /// <summary>The number of bytes outside a chunk's data.</summary>
    internal const int Framing = PngChunk.DataOffset + sizeof(uint);

    /// <summary>Appends a complete chunk with the supplied payload.</summary>
    /// <param name="destination">The PNG writer.</param>
    /// <param name="type">The four type bytes in big-endian order.</param>
    /// <param name="data">The chunk payload.</param>
    /// <param name="cancellationToken">Cancels the checksum calculation.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Write(IBufferWriter<byte> destination, uint type, ReadOnlySpan<byte> data, CancellationToken cancellationToken) =>
        Write(ref destination, type, data, cancellationToken);

    /// <summary>Appends a chunk to a writer whose state stays with the caller.</summary>
    /// <typeparam name="TWriter">The concrete writer type.</typeparam>
    /// <param name="destination">The PNG writer.</param>
    /// <param name="type">The four type bytes in big-endian order.</param>
    /// <param name="data">The chunk payload.</param>
    /// <param name="cancellationToken">Cancels the checksum calculation.</param>
    internal static void Write<TWriter>(ref TWriter destination, uint type, scoped ReadOnlySpan<byte> data, CancellationToken cancellationToken)
        where TWriter : IBufferWriter<byte>
    {
        var chunk = destination.GetSpan(Framing + data.Length);
        data.CopyTo(chunk[PngChunk.DataOffset..]);
        Finish(ref destination, chunk, type, data.Length, cancellationToken);
    }

    /// <summary>Frames payload bytes in the writer's uncommitted space and advances the writer.</summary>
    /// <typeparam name="TWriter">The concrete writer type.</typeparam>
    /// <param name="destination">The PNG writer holding the uncommitted chunk.</param>
    /// <param name="chunk">The span obtained from that writer.</param>
    /// <param name="type">The four type bytes in big-endian order.</param>
    /// <param name="length">The number of payload bytes.</param>
    /// <param name="cancellationToken">Cancels the checksum calculation.</param>
    internal static void Finish<TWriter>(ref TWriter destination, scoped Span<byte> chunk, uint type, int length, CancellationToken cancellationToken)
        where TWriter : IBufferWriter<byte>
    {
        BinaryPrimitives.WriteInt32BigEndian(chunk, length);
        BinaryPrimitives.WriteUInt32BigEndian(chunk[sizeof(uint)..], type);
        var cyclicRedundancyCheck = CyclicRedundancyCheck32.Compute(chunk.Slice(sizeof(uint), sizeof(uint) + length), cancellationToken);
        BinaryPrimitives.WriteUInt32BigEndian(chunk[(PngChunk.DataOffset + length)..], cyclicRedundancyCheck);
        destination.Advance(Framing + length);
    }
}
