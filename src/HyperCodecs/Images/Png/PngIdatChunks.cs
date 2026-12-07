// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Images.Png;

/// <summary>Frames one compressed byte stream into bounded IDAT or fdAT chunks.</summary>
internal static class PngIdatChunks
{
    /// <summary>Returns the unwritten payload area, reserving space for the framing.</summary>
    /// <typeparam name="TWriter">The concrete writer type.</typeparam>
    /// <param name="destination">The writer that owns the chunk's memory.</param>
    /// <param name="buffer">The destination state for the current chunk.</param>
    /// <returns>Writable memory up to the chunk's payload limit.</returns>
    internal static Span<byte> GetPayloadSpan<TWriter>(ref TWriter destination, ref PngIdatBuffer buffer)
        where TWriter : IBufferWriter<byte>
    {
        var prefix = buffer.PrefixLength;
        if (buffer.Chunk.IsEmpty)
        {
            buffer = buffer with { Chunk = destination.GetMemory(PngEncodedChunk.Framing + prefix + buffer.Capacity) };
        }

        return buffer.Chunk.Span.Slice(PngChunk.DataOffset + prefix + buffer.Length, buffer.Capacity - buffer.Length);
    }

    /// <summary>Counts compressed bytes and commits the chunk if it is full.</summary>
    /// <typeparam name="TWriter">The concrete writer type.</typeparam>
    /// <param name="destination">The writer that owns the chunk's memory.</param>
    /// <param name="buffer">The destination state for the current chunk.</param>
    /// <param name="count">The number of new bytes in the payload area.</param>
    /// <param name="cancellationToken">Cancels a chunk write.</param>
    internal static void Advance<TWriter>(ref TWriter destination, ref PngIdatBuffer buffer, int count, CancellationToken cancellationToken)
        where TWriter : IBufferWriter<byte>
    {
        buffer = buffer with { Length = buffer.Length + count };
        if (buffer.Length == buffer.Capacity)
        {
            Flush(ref destination, ref buffer, cancellationToken);
        }
    }

    /// <summary>Writes any uncommitted payload bytes as a complete chunk.</summary>
    /// <typeparam name="TWriter">The concrete writer type.</typeparam>
    /// <param name="destination">The writer that owns the chunk's memory.</param>
    /// <param name="buffer">The destination state for the current chunk.</param>
    /// <param name="cancellationToken">Cancels the chunk write.</param>
    internal static void Flush<TWriter>(ref TWriter destination, ref PngIdatBuffer buffer, CancellationToken cancellationToken)
        where TWriter : IBufferWriter<byte>
    {
        if (buffer.Length == 0)
        {
            return;
        }

        var chunk = buffer.Chunk.Span;
        var sequence = buffer.NextSequence;
        var prefix = buffer.PrefixLength;
        var type = PngChunk.ImageData;
        if (prefix != 0)
        {
            WriteSequence(chunk[PngChunk.DataOffset..], sequence);
            sequence++;
            type = PngAnimationReader.FrameData;
        }

        PngEncodedChunk.Finish(ref destination, chunk, type, prefix + buffer.Length, cancellationToken);
        buffer = buffer with { Chunk = default, Length = 0, NextSequence = sequence };
    }

    /// <summary>Writes a sequence number within the PNG four-byte unsigned integer range.</summary>
    /// <param name="destination">The sequence field.</param>
    /// <param name="sequence">The next shared fcTL/fdAT sequence number.</param>
    internal static void WriteSequence(Span<byte> destination, uint sequence)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(sequence, (uint)int.MaxValue);
        BinaryPrimitives.WriteUInt32BigEndian(destination, sequence);
    }
}
