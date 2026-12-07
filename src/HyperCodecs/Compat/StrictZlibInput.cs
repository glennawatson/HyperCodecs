// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if !NET11_0_OR_GREATER
namespace HyperCodecs.Compat;

/// <summary>Lets the stream inflater distinguish a missing zlib trailer from a finished stream.</summary>
/// <param name="source">The compressed bytes.</param>
internal sealed class StrictZlibInput(ReadOnlyMemory<byte> source) : Stream
{
    /// <summary>The compressed bytes when the caller owns memory.</summary>
    private readonly ReadOnlyMemory<byte> _source = source;

    /// <summary>The length of the borrowed input.</summary>
    private readonly int _borrowedLength;

    /// <summary>The start of borrowed bytes while pinned, or zero for memory input.</summary>
    private nint _borrowedAddress;

    /// <summary>The number of bytes already supplied to the inflater.</summary>
    private int _position;

    /// <summary>Initializes a new instance of the <see cref="StrictZlibInput"/> class.</summary>
    /// <param name="borrowedAddress">The start of compressed bytes pinned until this stream is disposed.</param>
    /// <param name="borrowedLength">The length of the compressed bytes.</param>
    internal StrictZlibInput(nint borrowedAddress, int borrowedLength)
        : this(default)
    {
        _borrowedAddress = borrowedAddress;
        _borrowedLength = borrowedLength;
    }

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
    /// <exception cref="InvalidDataException">The inflater needs bytes after the end of the payload.</exception>
    public override unsafe int Read(Span<byte> buffer)
    {
        var sourceBytes = _borrowedAddress == 0 ? _source.Span : new ReadOnlySpan<byte>((void*)_borrowedAddress, _borrowedLength);
        var remaining = sourceBytes[_position..];
        if (remaining.IsEmpty && !buffer.IsEmpty)
        {
            throw new InvalidDataException("Truncated zlib stream.");
        }

        var count = Math.Min(buffer.Length, remaining.Length);
        remaining[..count].CopyTo(buffer);
        _position += count;
        return count;
    }

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc />
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc />
    public override void Flush() => throw new NotSupportedException();

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        _borrowedAddress = 0;
        _position = _source.Length;
        base.Dispose(disposing);
    }
}
#endif
