// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Compat;

/// <summary>Owns compression state for one PNG or APNG write.</summary>
/// <typeparam name="TWriter">The concrete chunk writer type.</typeparam>
internal readonly record struct PngDeflateSession<TWriter> : IDisposable
    where TWriter : IBufferWriter<byte>
{
#if NET11_0_OR_GREATER
    /// <summary>The zlib quality corresponding to the stream's Fastest level.</summary>
    private const int FastestQuality = 1;

    /// <summary>The operation-owned span compressor.</summary>
    private readonly ZLibEncoder _encoder;

    /// <summary>The positive payload limit of each compressed chunk.</summary>
    private readonly int _capacity;
#else
    /// <summary>The chunk output stream shared by all frame compressors.</summary>
    private readonly PngIdatOutput<TWriter> _output;
#endif

    /// <summary>Cancels filtering, zlib compression and chunk writes.</summary>
    private readonly CancellationToken _cancellationToken;

#if NET11_0_OR_GREATER
    /// <summary>Initializes a new instance of the <see cref="PngDeflateSession{TWriter}"/> struct.</summary>
    /// <param name="encoder">The operation-owned span compressor.</param>
    /// <param name="capacity">The positive payload limit of each compressed chunk.</param>
    /// <param name="cancellationToken">Cancels compression.</param>
    private PngDeflateSession(ZLibEncoder encoder, int capacity, CancellationToken cancellationToken)
    {
        _encoder = encoder;
        _capacity = capacity;
        _cancellationToken = cancellationToken;
    }
#else
    /// <summary>Initializes a new instance of the <see cref="PngDeflateSession{TWriter}"/> struct.</summary>
    /// <param name="output">The reusable chunk output stream.</param>
    /// <param name="cancellationToken">Cancels compression.</param>
    private PngDeflateSession(PngIdatOutput<TWriter> output, CancellationToken cancellationToken)
    {
        _output = output;
        _cancellationToken = cancellationToken;
    }
#endif

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose()
#if NET11_0_OR_GREATER
        => _encoder.Dispose();
#else
        => _output.Dispose();
#endif

    /// <summary>Starts a compression session.</summary>
    /// <param name="destination">The initial chunk writer state.</param>
    /// <param name="capacity">The compressed chunk payload limit.</param>
    /// <param name="cancellationToken">Cancels compression.</param>
    /// <returns>The operation-owned compressor.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static PngDeflateSession<TWriter> Open(TWriter destination, int capacity, CancellationToken cancellationToken) =>
#if NET11_0_OR_GREATER
        new(new ZLibEncoder(FastestQuality), capacity, cancellationToken);
#else
        new(new PngIdatOutput<TWriter>(destination, capacity, cancellationToken), cancellationToken);
#endif

    /// <summary>Appends compressed scanlines for the default image or an animation frame.</summary>
    /// <typeparam name="TRows">The concrete filtered-block producer type.</typeparam>
    /// <param name="rows">The filtered-block producer for the image.</param>
    /// <param name="block">The reusable input scratch buffer, including room for a filter byte.</param>
    /// <param name="destination">Receives the compressed chunks.</param>
    /// <param name="sequence">The next fdAT sequence number, or the sentinel for IDAT.</param>
    /// <returns>The next unused sequence number, or the IDAT sentinel.</returns>
    internal uint Encode<TRows>(scoped TRows rows, scoped Span<byte> block, ref TWriter destination, uint sequence)
        where TRows : IPngFilteredRows, allows ref struct
    {
#if NET11_0_OR_GREATER
        // Every fdAT frame starts a new zlib stream; the default IDAT image starts with a fresh encoder.
        if (sequence != PngIdatBuffer.DefaultImage)
        {
            _encoder.Reset();
        }

        var output = new PngIdatBuffer(_capacity, default, 0, sequence);
        while (rows.HasMore)
        {
            var length = rows.ReadNext(block, _cancellationToken);
            CompressBlock(block[..length], ref destination, ref output, isFinalBlock: !rows.HasMore);
        }

        PngIdatChunks.Flush(ref destination, ref output, _cancellationToken);
        return output.NextSequence;
#else
        return PngDeflate.EncodeStream(_output, rows, block, ref destination, sequence, _cancellationToken);
#endif
    }

#if NET11_0_OR_GREATER
    /// <summary>Compresses one block, rolling over full chunks without flushing the zlib datastream.</summary>
    /// <param name="source">The next block of filtered bytes.</param>
    /// <param name="destination">The writer that owns the chunk's memory.</param>
    /// <param name="output">The chunk state holding the partial payload.</param>
    /// <param name="isFinalBlock">Whether this is the last block of image data.</param>
    /// <exception cref="InvalidOperationException">The compressor does not finish the block or make progress.</exception>
    private void CompressBlock(scoped ReadOnlySpan<byte> source, ref TWriter destination, ref PngIdatBuffer output, bool isFinalBlock)
    {
        while (true)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            var status = _encoder.Compress(source, PngIdatChunks.GetPayloadSpan(ref destination, ref output), out var consumed, out var written, isFinalBlock);
            PngIdatChunks.Advance(ref destination, ref output, written, _cancellationToken);
            source = source[consumed..];
            if (status == OperationStatus.Done && source.IsEmpty)
            {
                return;
            }

            // A final block can fill the chunk after consuming its last byte and need more room for the zlib trailer.
            if (status != OperationStatus.DestinationTooSmall || (consumed == 0 && written == 0))
            {
                throw new InvalidOperationException("The PNG zlib encoder could not finish the block.");
            }
        }
    }
#endif
}
