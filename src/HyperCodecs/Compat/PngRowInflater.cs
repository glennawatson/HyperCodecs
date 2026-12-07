// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if NET11_0_OR_GREATER
using System.Buffers;
#endif
using System.IO.Compression;
using System.Runtime.CompilerServices;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Compat;

/// <summary>Inflates validated PNG image or animation data into one requested scanline at a time.</summary>
internal ref struct PngRowInflater
{
#if NET11_0_OR_GREATER
    /// <summary>The span inflater shared by all scanlines.</summary>
    private readonly ZLibDecoder _decoder;

    /// <summary>The encoded file containing the compressed payloads.</summary>
    private ReadOnlySpan<byte> _source;

    /// <summary>The backing memory when the caller supplied memory rather than a span.</summary>
    private ReadOnlyMemory<byte> _sourceMemory;

    /// <summary>The remaining compressed payloads.</summary>
    private PngCompressedCursor _input;

    /// <summary>Whether the inflater reached the end of the zlib member.</summary>
    private bool _ended;
#else
    /// <summary>The reusable stream adapter for all members in the replay.</summary>
    private readonly ChunkStream _input;

    /// <summary>The stream inflater shared by all scanlines.</summary>
    private ZLibStream _decoder;
#endif

    /// <summary>Initializes a new instance of the <see cref="PngRowInflater"/> struct.</summary>
    /// <param name="source">The encoded PNG or APNG.</param>
    /// <param name="first">The first compressed payload.</param>
    /// <param name="compressedLength">The total validated payload length.</param>
    /// <param name="cancellationToken">Cancels inflation and payload traversal.</param>
    internal PngRowInflater(ReadOnlyMemory<byte> source, PngChunk first, int compressedLength, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
#if NET11_0_OR_GREATER
        _decoder = new();
        _source = source.Span;
        _sourceMemory = source;
        _input = new(first, compressedLength);
#else
        _input = new(source, 0, 0, first, compressedLength, cancellationToken);
        _decoder = new(_input, CompressionMode.Decompress, leaveOpen: true);
#endif
    }

#if NET11_0_OR_GREATER
    /// <summary>Initializes a new instance of the <see cref="PngRowInflater"/> struct.</summary>
    /// <param name="source">The encoded PNG file.</param>
    /// <param name="data">The validated IDAT payloads.</param>
    private PngRowInflater(ReadOnlySpan<byte> source, in PngData data)
    {
        _decoder = new();
        _source = source;
        _input = new(data.First, data.CompressedLength);
    }
#else
    /// <summary>Initializes a new instance of the <see cref="PngRowInflater"/> struct.</summary>
    /// <param name="address">The start of the encoded PNG file.</param>
    /// <param name="length">The size of the file.</param>
    /// <param name="data">The validated IDAT payloads.</param>
    /// <param name="cancellationToken">Cancels inflation and payload traversal.</param>
    private PngRowInflater(nint address, int length, in PngData data, CancellationToken cancellationToken)
    {
        _input = new(default, address, length, data.First, data.CompressedLength, cancellationToken);
        _decoder = new(_input, CompressionMode.Decompress, leaveOpen: true);
    }
#endif

    /// <summary>Decodes a PNG raster from borrowed input with the runtime's inflater.</summary>
    /// <param name="source">The encoded PNG file.</param>
    /// <param name="data">The validated IDAT payloads.</param>
    /// <param name="destination">The caller-owned output.</param>
    /// <param name="output">The source and destination layout.</param>
    /// <param name="palette">The validated palette.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    internal static void DecodeBorrowed(
        ReadOnlySpan<byte> source,
        in PngData data,
        Span<byte> destination,
        in PngDecodedRaster output,
        scoped ReadOnlySpan<uint> palette,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
#if NET11_0_OR_GREATER
        var inflater = new PngRowInflater(source, in data);
        PngStreamingScanlines.DecodeOwned(ref inflater, destination, in output, palette, cancellationToken);
#else
        unsafe
        {
            // The stream reads synchronously and is disposed before this pin ends.
            fixed (byte* address = source)
            {
                var inflater = new PngRowInflater((nint)address, source.Length, in data, cancellationToken);
                PngStreamingScanlines.DecodeOwned(ref inflater, destination, in output, palette, cancellationToken);
            }
        }
#endif
    }

    /// <summary>Releases the inflater and its input.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal readonly void Dispose()
    {
        _decoder.Dispose();
#if NET11_0_OR_GREATER
        GC.KeepAlive(MemoryInput.GetOwner(_sourceMemory));
#else
        _input.Dispose();
#endif
    }

    /// <summary>Starts an independent frame while retaining the operation's input or native state.</summary>
    /// <param name="source">The encoded APNG.</param>
    /// <param name="first">The next frame's first compressed payload.</param>
    /// <param name="compressedLength">The next frame's validated payload length.</param>
    internal void Reset(ReadOnlyMemory<byte> source, PngChunk first, int compressedLength)
    {
#if NET11_0_OR_GREATER
        _decoder.Reset();
        _source = source.Span;
        _sourceMemory = source;
        _input = new(first, compressedLength);
        _ended = false;
#else
        _decoder.Dispose();
        _input.Reset(source, first, compressedLength);
        _decoder = new(_input, CompressionMode.Decompress, leaveOpen: true);
#endif
    }

    /// <summary>Fills the destination with the next complete scanline.</summary>
    /// <param name="destination">The scanline, including its filter byte.</param>
    /// <param name="cancellationToken">Cancels inflation.</param>
    /// <exception cref="InvalidDataException">The zlib stream ends before the scanline is filled.</exception>
    internal void Read(scoped Span<byte> destination, CancellationToken cancellationToken)
    {
        if (Decode(destination, cancellationToken) != destination.Length)
        {
            throw new InvalidDataException("Truncated PNG scanline data.");
        }
    }

    /// <summary>Checks the zlib trailer and rejects output beyond the last scanline.</summary>
    /// <param name="cancellationToken">Cancels trailer validation.</param>
    /// <exception cref="InvalidDataException">The zlib stream expands beyond the declared raster.</exception>
    internal void Finish(CancellationToken cancellationToken)
    {
        Span<byte> extra = stackalloc byte[1];
        if (Decode(extra, cancellationToken) != 0)
        {
            throw new InvalidDataException("PNG scanline data exceeds the declared image size.");
        }
    }

    /// <summary>Inflates up to the requested amount of uncompressed data.</summary>
    /// <param name="destination">The available output space.</param>
    /// <param name="cancellationToken">Cancels inflation.</param>
    /// <returns>The number of bytes written.</returns>
    /// <exception cref="InvalidDataException">The zlib stream is malformed or truncated.</exception>
    private int Decode(scoped Span<byte> destination, CancellationToken cancellationToken)
    {
        var capacity = destination.Length;
#if NET11_0_OR_GREATER
        while (!_ended && !destination.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var status = _decoder.Decompress(_input.Current(_source), destination, out var consumed, out var written);
            _input.Advance(consumed, _source, cancellationToken);
            destination = destination[written..];
            _ended = status == OperationStatus.Done;
            if (!CanContinue(status, destination.IsEmpty, consumed))
            {
                throw new InvalidDataException("Invalid or truncated PNG zlib data.");
            }
        }
#else
        while (!destination.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var written = _decoder.Read(destination);
            if (written == 0)
            {
                break;
            }

            destination = destination[written..];
        }
#endif
        return capacity - destination.Length;
    }

#if NET11_0_OR_GREATER
    /// <summary>Checks whether an inflate result ended the member or can make progress.</summary>
    /// <param name="status">The result returned by the inflater.</param>
    /// <param name="full">Whether the requested output is full.</param>
    /// <param name="consumed">The compressed byte count consumed.</param>
    /// <returns>Whether the result is valid.</returns>
    private readonly bool CanContinue(OperationStatus status, bool full, int consumed) => status switch
    {
        OperationStatus.Done => true,
        OperationStatus.DestinationTooSmall => full,
        OperationStatus.NeedMoreData => consumed != 0 && _input.HasPayload,
        _ => false,
    };
#else
    /// <summary>Reads validated compressed payloads for a stream inflater without joining them.</summary>
    /// <param name="source">The encoded PNG or APNG when not borrowed.</param>
    /// <param name="borrowedAddress">The start of the borrowed, pinned PNG, or zero.</param>
    /// <param name="borrowedLength">The size of the borrowed PNG.</param>
    /// <param name="first">The first compressed payload.</param>
    /// <param name="compressedLength">The total validated payload length.</param>
    /// <param name="cancellationToken">Cancels reads and chunk traversal.</param>
    private sealed class ChunkStream(
        ReadOnlyMemory<byte> source,
        nint borrowedAddress,
        int borrowedLength,
        PngChunk first,
        int compressedLength,
        CancellationToken cancellationToken) : Stream
    {
        /// <summary>The size of a borrowed file.</summary>
        private readonly int _borrowedLength = borrowedLength;

        /// <summary>The current file when using the memory input.</summary>
        private ReadOnlyMemory<byte> _source = source;

        /// <summary>The file address while a borrowed input is pinned.</summary>
        private nint _borrowedAddress = borrowedAddress;

        /// <summary>The remaining compressed payloads.</summary>
        private PngCompressedCursor _input = new(first, compressedLength);

        /// <inheritdoc />
        public override bool CanRead => true;

        /// <inheritdoc />
        public override bool CanSeek => false;

        /// <inheritdoc />
        public override bool CanWrite => false;

        /// <inheritdoc />
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc />
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        /// <inheritdoc />
        /// <exception cref="InvalidDataException">The inflater needs input after the final payload.</exception>
        public override unsafe int Read(Span<byte> buffer)
        {
            var encoded = _borrowedAddress == 0 ? _source.Span : new ReadOnlySpan<byte>((void*)_borrowedAddress, _borrowedLength);
            var payload = _input.Current(encoded);
            if (payload.IsEmpty && !buffer.IsEmpty)
            {
                throw new InvalidDataException("Truncated PNG zlib stream.");
            }

            var count = Math.Min(buffer.Length, payload.Length);
            payload[..count].CopyTo(buffer);
            _input.Advance(count, encoded, cancellationToken);
            return count;
        }

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Flush() => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <summary>Starts reading another frame's validated chunks.</summary>
        /// <param name="frameSource">The encoded APNG.</param>
        /// <param name="first">The next frame's first compressed payload.</param>
        /// <param name="compressedLength">The next frame's validated payload length.</param>
        internal void Reset(ReadOnlyMemory<byte> frameSource, PngChunk first, int compressedLength)
        {
            _source = frameSource;
            _input = new(first, compressedLength);
        }

        /// <inheritdoc />
        protected override void Dispose(bool disposing)
        {
            _borrowedAddress = 0;
            _source = default;
            base.Dispose(disposing);
        }
    }
#endif
}
