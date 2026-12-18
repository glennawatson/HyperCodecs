// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if !NET11_0_OR_GREATER
using HyperCodecs.Images.Png;

namespace HyperCodecs.Compat;

/// <summary>Reads validated compressed payloads for a stream inflater without joining them.</summary>
/// <param name="source">The encoded PNG or APNG when not borrowed.</param>
/// <param name="borrowedAddress">The start of the borrowed, pinned PNG, or zero.</param>
/// <param name="borrowedLength">The size of the borrowed PNG.</param>
/// <param name="first">The first compressed payload.</param>
/// <param name="compressedLength">The total validated payload length.</param>
/// <param name="cancellationToken">Cancels reads and chunk traversal.</param>
internal sealed class PngChunkStream(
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
        var count = StrictZlibInput.CopyAvailable(_input.Current(encoded), buffer, "Truncated PNG zlib stream.");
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
