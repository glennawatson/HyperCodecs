// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Reads Huffman-coded JPEG data without consuming the following marker.</summary>
/// <param name="source">The entropy-coded bytes and their following marker.</param>
/// <param name="recoverTruncated">Whether to signal physical input exhaustion without throwing.</param>
/// <param name="unstuffed">Whether all bytes, including FF, carry entropy bits.</param>
internal ref struct JpegEntropyBits(ReadOnlySpan<byte> source, bool recoverTruncated, bool unstuffed)
{
    /// <summary>The number of bits carried in an entropy byte.</summary>
    internal const int ByteBits = 8;

    /// <summary>The number of entropy bytes that fit alongside less than one byte of unread bits.</summary>
    private const int RefillBytes = sizeof(uint) - 1;

    /// <summary>The number of bits added by a word refill.</summary>
    private const int RefillBits = RefillBytes * ByteBits;

    /// <summary>The original source length including following marker bytes.</summary>
    private readonly int _length = source.Length;

    /// <summary>The bytes not yet loaded into the bit buffer.</summary>
    private ReadOnlySpan<byte> _remaining = source;

    /// <summary>The buffered bits, with the newest bit in the least significant position.</summary>
    private uint _bits;

    /// <summary>The number of unread bits in the buffer.</summary>
    private int _count;

    /// <summary>Initializes a new instance of the <see cref="JpegEntropyBits"/> struct that rejects incomplete entropy data.</summary>
    /// <param name="source">The entropy-coded bytes and their following marker.</param>
    internal JpegEntropyBits(ReadOnlySpan<byte> source)
        : this(source, false, false)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="JpegEntropyBits"/> struct for a stuffed JPEG scan.</summary>
    /// <param name="source">The entropy-coded bytes and their following marker.</param>
    /// <param name="recoverTruncated">Whether to report exhaustion without throwing.</param>
    internal JpegEntropyBits(ReadOnlySpan<byte> source, bool recoverTruncated)
        : this(source, recoverTruncated, false)
    {
    }

    /// <summary>Gets the number of compressed bytes consumed.</summary>
    internal readonly int Consumed => _length - _remaining.Length;

    /// <summary>Gets whether a required entropy byte or restart marker could not be read at physical end.</summary>
    internal bool FailedAtEnd { get; private set; }

    /// <summary>Checks whether the byte stream has ended or contains only a truncated marker prefix.</summary>
    /// <param name="remaining">The unread bytes.</param>
    /// <returns>Whether no complete entropy byte or marker remains.</returns>
    internal static bool IsIncompleteMarker(ReadOnlySpan<byte> remaining) => remaining.IndexOfAnyExcept(byte.MaxValue) < 0;

    /// <summary>Reads bits in the stream's most-significant-bit-first order.</summary>
    /// <param name="count">The number of bits to read.</param>
    /// <returns>The right-aligned bits, or zero when compatibility mode signals exhaustion through <see cref="FailedAtEnd"/>.</returns>
    /// <exception cref="InvalidDataException">The stream ends before the requested bits.</exception>
    internal int Read(int count)
    {
        while (_count < count)
        {
            if (TryRefill())
            {
                continue;
            }

            if (RecoverAtEnd())
            {
                return 0;
            }

            throw new InvalidDataException("Truncated JPEG entropy data or unexpected marker.");
        }

        _count -= count;
        return (int)((_bits >> _count) & Mask(count));
    }

    /// <summary>Looks ahead one byte of entropy bits without consuming a marker or dropping buffered bits.</summary>
    /// <returns>The next eight bits, or -1 when fewer are available.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int PeekByte() => _count >= ByteBits || TryRefill() ? (byte)(_bits >> (_count - ByteBits)) : -1;

    /// <summary>Consumes bits already inspected in the lookahead byte.</summary>
    /// <param name="count">The number of available bits to consume.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Skip(int count) => _count -= count;

    /// <summary>Consumes the byte-alignment padding after an entropy segment.</summary>
    /// <exception cref="InvalidDataException">The remaining bits are not the required one-bit padding.</exception>
    internal void Finish()
    {
        var mask = Mask(_count);
        if (_count >= ByteBits || (_bits & mask) != mask)
        {
            throw new InvalidDataException("Invalid JPEG entropy padding.");
        }

        _count = 0;
    }

    /// <summary>Aligns the buffer and checks the next restart marker.</summary>
    /// <param name="index">The expected index in the repeating sequence of restart markers.</param>
    /// <exception cref="InvalidDataException">The next marker is not the expected restart marker.</exception>
    internal void Restart(int index)
    {
        Finish();
        if (!JpegHeader.TryReadMarker(ref _remaining, out var marker))
        {
            if (RecoverAtEnd())
            {
                return;
            }

            throw new InvalidDataException("Missing JPEG restart marker.");
        }

        if (marker != JpegMarker.DefineRestart0 + index)
        {
            throw new InvalidDataException("Invalid JPEG restart marker sequence.");
        }
    }

    /// <summary>Returns the mask for a field of the requested width.</summary>
    /// <param name="count">The field width.</param>
    /// <returns>The mask of low bits.</returns>
    private static uint Mask(int count) => (1U << count) - 1;

    /// <summary>Marks physical input exhaustion without treating a complete unexpected marker as truncation.</summary>
    /// <returns>Whether the reader can recover the available coefficients.</returns>
    private bool RecoverAtEnd()
    {
        FailedAtEnd = recoverTruncated && IsIncompleteMarker(_remaining);
        return FailedAtEnd;
    }

    /// <summary>Buffers three unescaped bytes at once without reading through a marker.</summary>
    /// <returns>Whether more entropy bits are available.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool TryRefill()
    {
        // Check the machine word for any FF byte before using its leading three bytes.
        const uint Ones = 0x0101_0101;
        const uint HighBits = 0x8080_8080;
        if (_count < ByteBits && _remaining.Length >= sizeof(uint))
        {
            var word = BinaryPrimitives.ReadUInt32BigEndian(_remaining);
            var inverted = ~word;
            if (unstuffed || ((inverted - Ones) & ~inverted & HighBits) == 0)
            {
                _bits = (_bits << RefillBits) | (word >> ByteBits);
                _count += RefillBits;
                _remaining = _remaining[RefillBytes..];
                return true;
            }
        }

        return TryRefillByte();
    }

    /// <summary>Buffers one entropy byte and consumes its stuffing byte if present (T.81 F.2.2.5).</summary>
    /// <returns>Whether the next source byte was entropy data, not a marker or end of input.</returns>
    private bool TryRefillByte()
    {
        if (_remaining.IsEmpty)
        {
            return false;
        }

        var value = _remaining[0];
        var length = 1;
        if (value == byte.MaxValue && !unstuffed)
        {
            if (_remaining.Length <= 1 || _remaining[1] != 0)
            {
                return false;
            }

            length++;
        }

        _remaining = _remaining[length..];
        _bits = (_bits << ByteBits) | value;
        _count += ByteBits;
        return true;
    }
}
