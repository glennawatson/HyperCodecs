// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Diagnostics;

namespace HyperCodecs.Containers;

/// <summary>
/// A sliding window over a file for container readers: it hands out spans of the bytes at any offset, reading the file in large
/// chunks so a reader that takes a few hundred bytes at a time makes few reads.
/// </summary>
[DebuggerDisplay("FileWindow: {_start} + {_length}")]
internal sealed class FileWindow
{
    /// <summary>The bytes read from the file at a time.</summary>
    private const int ReadSize = 65_536;

    /// <summary>The file.</summary>
    private readonly Stream _stream;

    /// <summary>The bytes held.</summary>
    private byte[] _buffer = ArrayPool<byte>.Shared.Rent(ReadSize << 1);

    /// <summary>The file offset of the first byte held.</summary>
    private long _start;

    /// <summary>The number of bytes held.</summary>
    private int _length;

    /// <summary>Initializes a new instance of the <see cref="FileWindow"/> class.</summary>
    /// <param name="stream">The file; it must be able to seek.</param>
    internal FileWindow(Stream stream)
    {
        _stream = stream;

        // Asking a file stream for its length is a system call, so it is asked again only for bytes past the end last seen.
        Length = stream.Length;
    }

    /// <summary>Gets the length of the file when it was last asked.</summary>
    internal long Length { get; private set; }

    /// <summary>Gets the bytes from an offset.</summary>
    /// <param name="offset">The file offset.</param>
    /// <param name="minimum">The bytes wanted; fewer come back only at the end of the file.</param>
    /// <returns>The bytes from the offset, at least <paramref name="minimum"/> of them unless the file ends first.</returns>
    internal ReadOnlySpan<byte> Get(long offset, int minimum)
    {
        if (offset < 0 || (offset >= Length && offset >= (Length = _stream.Length)))
        {
            return default;
        }

        var relative = offset - _start;
        if (relative >= 0 && relative + minimum <= _length)
        {
            return _buffer.AsSpan((int)relative, _length - (int)relative);
        }

        Move(offset);
        if (_buffer.Length < minimum + ReadSize)
        {
            var larger = ArrayPool<byte>.Shared.Rent(minimum + ReadSize);
            Buffer.BlockCopy(_buffer, 0, larger, 0, _length);
            ArrayPool<byte>.Shared.Return(_buffer);
            _buffer = larger;
        }

        while (_length < minimum)
        {
            _stream.Position = _start + _length;
            var read = _stream.Read(_buffer, _length, _buffer.Length - _length);
            if (read == 0)
            {
                break;
            }

            _length += read;
        }

        return _buffer.AsSpan(0, _length);
    }

    /// <summary>Gives the buffer back to the pool; the window is not used afterwards. The stream is not closed.</summary>
    internal void Release()
    {
        var buffer = _buffer;
        _buffer = [];
        _length = 0;
        if (buffer.Length > 0)
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Makes the window start at an offset, keeping the bytes it already holds from there on.</summary>
    /// <param name="offset">The file offset.</param>
    private void Move(long offset)
    {
        var relative = offset - _start;
        if (relative >= 0 && relative <= _length)
        {
            Buffer.BlockCopy(_buffer, (int)relative, _buffer, 0, _length - (int)relative);
            _length -= (int)relative;
        }
        else
        {
            _length = 0;
        }

        _start = offset;
    }
}
