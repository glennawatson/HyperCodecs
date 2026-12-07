// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.IO.Compression;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Compat;

/// <summary>Compresses filtered PNG rows to one zlib datastream in IDAT or fdAT chunks.</summary>
internal static class PngDeflate
{
    /// <summary>Appends the compressed scanlines using bounded output chunks.</summary>
    /// <param name="rows">The filtered-block producer for the image.</param>
    /// <param name="block">The reusable input scratch buffer, including room for a filter byte.</param>
    /// <param name="destination">Receives the IDAT chunks.</param>
    /// <param name="capacity">The positive payload limit of one IDAT chunk.</param>
    /// <param name="cancellationToken">Cancels filtering, compression and chunk writes.</param>
    internal static void Encode(scoped PngFilteredRows rows, scoped Span<byte> block, IBufferWriter<byte> destination, int capacity, CancellationToken cancellationToken)
    {
        using var session = PngDeflateSession<IBufferWriter<byte>>.Open(destination, capacity, cancellationToken);
        _ = session.Encode(rows, block, ref destination, PngIdatBuffer.DefaultImage);
    }

    /// <summary>Appends the compressed scanlines using the stream fallback.</summary>
    /// <param name="rows">The filtered-block producer for the image.</param>
    /// <param name="block">The reusable input scratch buffer, including room for a filter byte.</param>
    /// <param name="destination">Receives the IDAT chunks.</param>
    /// <param name="capacity">The positive payload limit of one IDAT chunk.</param>
    /// <param name="cancellationToken">Cancels filtering, compression and chunk writes.</param>
    internal static void EncodeThroughStream(scoped PngFilteredRows rows, scoped Span<byte> block, IBufferWriter<byte> destination, int capacity, CancellationToken cancellationToken)
    {
        using var output = new PngIdatOutput<IBufferWriter<byte>>(destination, capacity, cancellationToken);
        _ = EncodeStream(output, rows, block, ref destination, PngIdatBuffer.DefaultImage, cancellationToken);
    }

    /// <summary>Writes one stream through the runtime-compatible compression path.</summary>
    /// <typeparam name="TRows">The concrete filtered-block producer type.</typeparam>
    /// <typeparam name="TWriter">The concrete chunk writer type.</typeparam>
    /// <param name="output">Adapts the chunk writer for the stream compressor.</param>
    /// <param name="rows">The filtered-block producer for the image.</param>
    /// <param name="block">The reusable input scratch buffer, including room for a filter byte.</param>
    /// <param name="destination">Receives the compressed chunks.</param>
    /// <param name="sequence">The next fdAT sequence number, or the sentinel for IDAT.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The next unused sequence number, or the IDAT sentinel.</returns>
    internal static uint EncodeStream<TRows, TWriter>(
        PngIdatOutput<TWriter> output,
        scoped TRows rows,
        scoped Span<byte> block,
        ref TWriter destination,
        uint sequence,
        CancellationToken cancellationToken)
        where TRows : IPngFilteredRows, allows ref struct
        where TWriter : IBufferWriter<byte>
    {
        output.Begin(destination, sequence);
        using (var compression = new ZLibStream(output, CompressionLevel.Fastest, leaveOpen: true))
        {
            while (rows.HasMore)
            {
                var length = rows.ReadNext(block, cancellationToken);
                compression.Write(block[..length]);
            }
        }

        output.Flush();

        // The stream must own its writer while zlib is active. Pass the finished state back once.
        destination = output.Destination;
        return output.NextSequence;
    }
}
