// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images;

/// <summary>Reads fax codewords with either byte fill order and checked consumption.</summary>
internal ref struct FaxBits
{
    /// <summary>The number of bits in one encoded byte.</summary>
    internal const int BitsPerByte = 8;

    /// <summary>The mask that keeps the bit offset within a byte.</summary>
    internal const int ByteMask = BitsPerByte - 1;

    /// <summary>The length of the line synchronization code and each half of the end-of-block marker.</summary>
    internal const int EndCodeWidth = 12;

    /// <summary>The width of the pair of line codes that ends a Group 4 block.</summary>
    private const int EndBlockWidth = EndCodeWidth + EndCodeWidth;

    /// <summary>The T.6 end-of-block marker.</summary>
    private const int EndBlockCode = (1 << EndCodeWidth) | 1;

    /// <summary>The number of bits held by a full window.</summary>
    private const int WindowBits = sizeof(ulong) * BitsPerByte;

    /// <summary>The number of bits loaded by a word refill.</summary>
    private const int RefillBits = sizeof(uint) * BitsPerByte;

    /// <summary>The encoded bytes.</summary>
    private readonly ReadOnlySpan<byte> _source;

    /// <summary>Whether each input byte is stored least significant bit first.</summary>
    private readonly bool _reverseBytes;

    /// <summary>The unread bits, aligned at the top.</summary>
    private ulong _window;

    /// <summary>The number of bits held by the window.</summary>
    private int _available;

    /// <summary>The next byte to load.</summary>
    private int _offset;

    /// <summary>Initializes a new instance of the <see cref="FaxBits"/> struct.</summary>
    /// <param name="source">The encoded bytes.</param>
    /// <param name="reverseBytes">Whether the input bytes use reversed bit order.</param>
    /// <param name="cancellationToken">Cancels the fax block operation.</param>
    internal FaxBits(ReadOnlySpan<byte> source, bool reverseBytes, CancellationToken cancellationToken)
    {
        _source = source;
        _reverseBytes = reverseBytes;
        CancellationToken = cancellationToken;
    }

    /// <summary>Gets the cancellation token for this fax block.</summary>
    internal readonly CancellationToken CancellationToken { get; }

    /// <summary>Gets the bytes consumed, including the last partial byte.</summary>
    internal readonly int BytesConsumed => _offset - (_available / BitsPerByte);

    /// <summary>Gets whether the read position is byte-aligned.</summary>
    internal readonly bool IsAligned => (_available & ByteMask) == 0;

    /// <summary>Looks ahead at a codeword, supplying trailing zeros if the source ends.</summary>
    /// <param name="width">The number of bits, from 1 to 24.</param>
    /// <returns>The unsigned codeword prefix.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int Peek(int width)
    {
        if (_available < width)
        {
            Refill();
        }

        return (int)(_window >> (WindowBits - width));
    }

    /// <summary>Consumes bits after looking up a codeword.</summary>
    /// <param name="width">The number of bits to consume.</param>
    /// <exception cref="InvalidDataException">The codeword extends past the source.</exception>
    internal void Skip(int width)
    {
        if (!TrySkip(width))
        {
            FaxReadErrors.Throw(FaxReadError.EndOfInput);
        }
    }

    /// <summary>Consumes bits after code lookup without throwing on truncated input.</summary>
    /// <param name="width">The number of bits to consume.</param>
    /// <returns>True if all the bits were available.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool TrySkip(int width)
    {
        if (width > _available)
        {
            return false;
        }

        _window <<= width;
        _available -= width;
        return true;
    }

    /// <summary>Discards unused bits at the end of a byte-aligned scan line.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Align() => Skip(_available & ByteMask);

    /// <summary>Advances to the next byte boundary if the skipped bits are all zero.</summary>
    /// <returns>Whether the reader was aligned without consuming sample data.</returns>
    internal bool TryAlignWithZeroFill()
    {
        var padding = _available & ByteMask;
        if (padding != 0 && Peek(padding) != 0)
        {
            return false;
        }

        Skip(padding);
        return true;
    }

    /// <summary>Reads a T.4 end-of-line code with its preceding fill bits (4.1.2 and 4.1.3).</summary>
    /// <exception cref="InvalidDataException">The synchronization code is absent.</exception>
    internal void ReadEndOfLine()
    {
        if (!TryReadEndOfLine())
        {
            throw new InvalidDataException("The T.4 scan line has no end-of-line code.");
        }
    }

    /// <summary>Consumes an optional EOL after zero fill without changing the reader if it is absent.</summary>
    /// <returns>Whether the full code was present.</returns>
    internal bool TryReadEndOfLine()
    {
        var prefix = Peek(EndCodeWidth);
        if (prefix == 1)
        {
            Skip(EndCodeWidth);
            return true;
        }

        return prefix == 0 && _available >= EndCodeWidth && TryReadFilledEndOfLine();
    }

    /// <summary>Consumes the exact T.6 end-of-block marker, if present at the current row boundary.</summary>
    /// <returns>True when both marker words were present and consumed.</returns>
    internal bool TryReadEndOfBlockMarker()
    {
        if (Peek(EndCodeWidth) != 1 || Peek(EndBlockWidth) != EndBlockCode)
        {
            return false;
        }

        Skip(EndBlockWidth);
        return true;
    }

    /// <summary>Searches damaged data for the next complete T.4 line synchronization code.</summary>
    /// <returns>True if the reader advanced to the bit after an EOL.</returns>
    internal bool TrySeekEndOfLine()
    {
        while (true)
        {
            CancellationToken.ThrowIfCancellationRequested();
            var prefix = Peek(EndCodeWidth);
            if (_available < EndCodeWidth)
            {
                return false;
            }

            if (prefix <= 1)
            {
                return TryReadEndOfLine();
            }

            // Skip through the last set bit in the prefix. A later marker needs eleven zeros after it.
            Skip(EndCodeWidth - BitOperations.TrailingZeroCount((uint)prefix));
        }
    }

    /// <summary>Checks for EOD with at most seven final zero padding bits remaining.</summary>
    /// <returns>Whether no further row code can follow.</returns>
    internal bool IsAtEnd()
    {
        var nextByte = Peek(BitsPerByte);
        return _available < BitsPerByte && nextByte == 0;
    }

    /// <summary>Reads a T.6 end marker and advances to the next byte boundary.</summary>
    /// <param name="requireZeroPadding">Whether the enclosing format validates the unused bits.</param>
    /// <returns>The byte offset after the padding.</returns>
    /// <exception cref="InvalidDataException">The end marker is absent or required zero padding is nonzero.</exception>
    internal int ReadEndOfBlock(bool requireZeroPadding)
    {
        CancellationToken.ThrowIfCancellationRequested();
        if (!TryReadEndOfBlockMarker())
        {
            throw new InvalidDataException("The T.6 end-of-block marker is absent.");
        }

        var padding = _available & ByteMask;
        if (requireZeroPadding && padding != 0 && Peek(padding) != 0)
        {
            throw new InvalidDataException("The T.6 end-of-block padding is not zero.");
        }

        Skip(padding);
        return BytesConsumed;
    }

    /// <summary>Loads up to four source bytes after the buffered bits.</summary>
    private void Refill()
    {
        var pending = _source[_offset..];
        if (pending.Length >= sizeof(uint))
        {
            // Peek refills below 24 buffered bits, so the word cannot overrun the window.
            var word = BinaryPrimitives.ReadUInt32BigEndian(pending);
            _window |= (ulong)(_reverseBytes ? FaxByteOrder.Reverse(word) : word) << (WindowBits - RefillBits - _available);
            _available += RefillBits;
            _offset += sizeof(uint);
            return;
        }

        foreach (var next in pending)
        {
            var value = _reverseBytes ? FaxByteOrder.Reverse(next) : next;
            _window |= (ulong)value << (WindowBits - BitsPerByte - _available);
            _available += BitsPerByte;
        }

        _offset = _source.Length;
    }

    /// <summary>Searches for the marker after at least twelve leading zeros.</summary>
    /// <returns>Whether a one bit terminates the zero fill.</returns>
    private bool TryReadFilledEndOfLine()
    {
        var probe = this;
        while (true)
        {
            CancellationToken.ThrowIfCancellationRequested();
            if (probe._window != 0)
            {
                probe.Skip(BitOperations.LeadingZeroCount(probe._window) + 1);
                this = probe;
                return true;
            }

            if (probe._offset == _source.Length)
            {
                return false;
            }

            probe._available = 0;
            probe.Refill();
        }
    }
}
