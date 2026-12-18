// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if !NET11_0_OR_GREATER
namespace HyperCodecs.Compat;

/// <summary>
/// Gives an inflater the bytes of one buffer, and notes when it asks for more than there are. The inflater of .NET 10 does not report data that
/// stops before its last block, but it asks for more input when it needs it.
/// </summary>
/// <param name="source">The bytes.</param>
/// <param name="used">The bytes in use.</param>
internal sealed class ScreenVideoRunDryStream(byte[] source, int used) : Stream
{
    /// <summary>The next byte to give.</summary>
    private int _position;

    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <summary>Gets a value indicating whether the inflater asked for a byte after the last one was given.</summary>
    internal bool RanDry { get; private set; }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        var count = Math.Min(buffer.Length, used - _position);
        if (count == 0)
        {
            RanDry = true;
            return 0;
        }

        source.AsSpan(_position, count).CopyTo(buffer);
        _position += count;
        return count;
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Flush() => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
#endif
