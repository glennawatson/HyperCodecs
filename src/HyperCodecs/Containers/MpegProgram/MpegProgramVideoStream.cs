// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.MpegProgram;

/// <summary>Presents the indexed video payloads as one seekable bitstream without copying the complete stream.</summary>
/// <param name="source">The original program stream.</param>
/// <param name="segments">The physical and logical position of each video payload.</param>
internal sealed class MpegProgramVideoStream(Stream source, List<MpegProgramVideoSegment> segments) : Stream
{
    /// <summary>The next byte in the joined video stream.</summary>
    private long _position;

    /// <summary>The last segment visited by a read.</summary>
    private int _segmentIndex;

    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanSeek => true;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length => segments[^1].VideoEnd;

    /// <inheritdoc/>
    public override long Position
    {
        get => _position;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _position = value;
        }
    }

    /// <summary>Gets or sets a value indicating whether disposal closes the original stream.</summary>
    internal bool OwnsSource { get; set; }

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin)
    {
        var start = origin switch
        {
            SeekOrigin.Begin => 0,
            SeekOrigin.Current => _position,
            SeekOrigin.End => Length,
            _ => throw new ArgumentOutOfRangeException(nameof(origin)),
        };

        Position = checked(start + offset);
        return _position;
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        var written = 0;
        if (!buffer.IsEmpty && _position < Length)
        {
            FindSegment();
            written = ReadSegments(buffer);
        }

        return written;
    }

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing && OwnsSource)
        {
            source.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>Fills the destination across packet boundaries in elementary-stream order.</summary>
    /// <param name="buffer">The destination for the joined video bytes.</param>
    /// <returns>The number of bytes read before filling the buffer or reaching end of stream.</returns>
    private int ReadSegments(Span<byte> buffer)
    {
        var written = 0;
        while (written < buffer.Length && _segmentIndex < segments.Count)
        {
            var segment = segments[_segmentIndex];
            var relative = (int)(_position - segment.VideoOffset);
            var length = Math.Min(segment.Length - relative, buffer.Length - written);
            source.Position = segment.FileOffset + relative;
            var read = source.Read(buffer.Slice(written, length));
            if (read == 0)
            {
                break;
            }

            written += read;
            _position += read;
            if (_position == segment.VideoEnd)
            {
                _segmentIndex++;
            }
        }

        return written;
    }

    /// <summary>Finds the segment containing the next byte after a position change.</summary>
    private void FindSegment()
    {
        if (_segmentIndex < segments.Count && _position >= segments[_segmentIndex].VideoOffset && _position < segments[_segmentIndex].VideoEnd)
        {
            return;
        }

        var first = 0;
        var end = segments.Count;
        while (first < end)
        {
            var middle = first + ((end - first) >> 1);
            if (segments[middle].VideoEnd <= _position)
            {
                first = middle + 1;
            }
            else
            {
                end = middle;
            }
        }

        _segmentIndex = first;
    }
}
