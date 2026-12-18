// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Png;

/// <summary>Splits separate zlib streams into bounded PNG image-data chunks.</summary>
/// <typeparam name="TWriter">The concrete chunk writer type.</typeparam>
/// <param name="destination">Receives complete PNG chunks.</param>
/// <param name="capacity">The maximum compressed bytes in one chunk.</param>
/// <param name="cancellationToken">Cancels compressed writes.</param>
internal sealed class PngIdatOutput<TWriter>(TWriter destination, int capacity, CancellationToken cancellationToken) : Stream
    where TWriter : IBufferWriter<byte>
{
    /// <summary>The chunk writer and any state changed by reserving or committing bytes.</summary>
    private TWriter _destination = destination;

    /// <summary>Frames and commits the compressed bytes.</summary>
    private PngIdatBuffer _chunks = new(capacity, default, 0, PngIdatBuffer.DefaultImage);

    /// <inheritdoc />
    public override bool CanRead => false;

    /// <inheritdoc />
    public override bool CanSeek => false;

    /// <inheritdoc />
    public override bool CanWrite => true;

    /// <inheritdoc />
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc />
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <summary>Gets the number to use for the next sequenced chunk.</summary>
    internal uint NextSequence => _chunks.NextSequence;

    /// <summary>Gets the updated writer after the compressed stream has finished.</summary>
    internal TWriter Destination => _destination;

    /// <inheritdoc />
    public override void Flush() => PngIdatChunks.Flush(ref _destination, ref _chunks, cancellationToken);

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    /// <inheritdoc />
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        cancellationToken.ThrowIfCancellationRequested();
        while (!buffer.IsEmpty)
        {
            var payload = PngIdatChunks.GetPayloadSpan(ref _destination, ref _chunks);
            var count = Math.Min(buffer.Length, payload.Length);
            buffer[..count].CopyTo(payload);
            buffer = buffer[count..];
            PngIdatChunks.Advance(ref _destination, ref _chunks, count, cancellationToken);
        }
    }

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc />
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <summary>Starts a fresh datastream after the previous stream was committed.</summary>
    /// <param name="destination">The writer state after writing the next frame's control chunk.</param>
    /// <param name="sequence">The next sequence number, or the IDAT sentinel.</param>
    internal void Begin(TWriter destination, uint sequence)
    {
        _destination = destination;
        _chunks = new(_chunks.Capacity, default, 0, sequence);
    }
}
