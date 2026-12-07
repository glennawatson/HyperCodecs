// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if !NET11_0_OR_GREATER
using System.Buffers;
using System.IO.Compression;

namespace HyperCodecs.Compat;

/// <summary>Adapts the compressed output to the stream API without owning the writer.</summary>
/// <param name="destination">The compressed output.</param>
internal sealed class ZlibMemberOutputStream(IBufferWriter<byte> destination) : Stream
{
    /// <inheritdoc/>
    public override bool CanRead => false;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => true;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <summary>Gets or sets the compressor for the current member.</summary>
    internal ZLibStream? Encoder { get; set; }

    /// <inheritdoc/>
    public override void Flush()
    {
        // Output is forwarded by Write.
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    /// <inheritdoc/>
    public override void Write(ReadOnlySpan<byte> buffer) => destination.Write(buffer);

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Encoder?.Dispose();
            Encoder = null;
        }

        base.Dispose(disposing);
    }
}
#endif
