// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXl;

/// <summary>Reads the least-significant-bit-first JPEG XL coding syntax.</summary>
internal ref struct JpegXlBits
{
    /// <summary>The bit width of a four-way selector.</summary>
    internal const int Selector = 2;

    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bytes in the current codestream section.</summary>
    private readonly ReadOnlySpan<byte> _source;

    /// <summary>The starting byte of the next unread bit.</summary>
    private int _offset;

    /// <summary>The offset of the next unread bit inside its byte.</summary>
    private int _bit;

    /// <summary>Initializes a new instance of the <see cref="JpegXlBits"/> struct.</summary>
    /// <param name="source">The section's bytes.</param>
    internal JpegXlBits(ReadOnlySpan<byte> source) => _source = source;

    /// <summary>Gets the number of bits that remain.</summary>
    internal readonly long Remaining => (((long)_source.Length - _offset) * ByteBits) - _bit;

    /// <summary>Reads a flag bit.</summary>
    /// <returns>The flag value.</returns>
    internal bool Flag() => Read(1) != 0;

    /// <summary>Reads an unsigned field in ISO/IEC 18181-1:2024 clause B.2.1 bit order.</summary>
    /// <param name="count">The field width.</param>
    /// <returns>The field value.</returns>
    /// <exception cref="InvalidDataException">The input ends inside the field.</exception>
    internal uint Read(int count)
    {
        if (Remaining < count)
        {
            throw new InvalidDataException("Truncated JPEG XL bitstream.");
        }

        var result = 0U;
        var shift = 0;
        while (shift < count)
        {
            var take = Math.Min(count - shift, ByteBits - _bit);
            result |= (((uint)_source[_offset] >> _bit) & ((1U << take) - 1)) << shift;
            shift += take;
            _bit += take;
            _offset += _bit / ByteBits;
            _bit %= ByteBits;
        }

        return result;
    }

    /// <summary>Reads and validates byte-alignment padding.</summary>
    /// <exception cref="InvalidDataException">A padding bit is nonzero.</exception>
    internal void Align()
    {
        if (_bit != 0 && Read(ByteBits - _bit) != 0)
        {
            throw new InvalidDataException("Nonzero JPEG XL byte-alignment padding.");
        }
    }

    /// <summary>Gets an exact number of aligned bytes.</summary>
    /// <param name="length">The length in bytes.</param>
    /// <returns>The next section.</returns>
    /// <exception cref="InvalidDataException">The section exceeds the available input.</exception>
    internal ReadOnlySpan<byte> ReadSection(int length)
    {
        Align();
        if (length > _source.Length - _offset)
        {
            throw new InvalidDataException("Truncated JPEG XL section.");
        }

        var result = _source.Slice(_offset, length);
        _offset += length;
        return result;
    }
}
