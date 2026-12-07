// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Packs scan bits and applies T.81 B.1.1.5 byte stuffing.</summary>
/// <typeparam name="TWriter">A reference or copyable view of the same scan destination.</typeparam>
/// <param name="destination">The output positioned at the scan payload.</param>
/// <param name="scratch">The nonempty buffer that batches encoded bytes.</param>
internal ref struct JpegEntropyWriter<TWriter>(TWriter destination, Span<byte> scratch)
    where TWriter : IBufferWriter<byte>, allows ref struct
{
    /// <summary>The number of bits in one byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The number of bits drained together from the register.</summary>
    private const int WordBits = sizeof(uint) * ByteBits;

    /// <summary>A one in the lowest bit of each byte.</summary>
    private const uint ByteOnes = 0x01010101U;

    /// <summary>A one in the highest bit of each byte.</summary>
    private const uint ByteHighBits = 0x80808080U;

    /// <summary>The low-bit mask that extracts a canonical code's length.</summary>
    private const uint LengthMask = (1U << JpegEncoderTables.LengthBits) - 1;

    /// <summary>The pending encoded bytes.</summary>
    private readonly Span<byte> _scratch = scratch;

    /// <summary>The destination of the packed scan bytes.</summary>
    private readonly TWriter _destination = destination;

    /// <summary>The bit register with pending bits in its least significant positions.</summary>
    private ulong _bits;

    /// <summary>The number of pending bits in the register.</summary>
    private int _count;

    /// <summary>The number of bytes waiting to be written to the destination.</summary>
    private int _length;

    /// <summary>Writes a canonical Huffman code followed by its magnitude bits.</summary>
    /// <param name="packedCode">The code and its bit count.</param>
    /// <param name="magnitude">The right-aligned magnitude.</param>
    /// <param name="category">The magnitude bit count.</param>
    internal void Write(uint packedCode, uint magnitude, int category)
    {
        var length = (int)(packedCode & LengthMask);
        var code = packedCode >> JpegEncoderTables.LengthBits;
        WriteBits((code << category) | magnitude, length + category);
    }

    /// <summary>Aligns the current interval with one bits and appends an unstuffed restart marker (T.81 E.1.3 and F.1.2.3).</summary>
    /// <param name="index">The restart index, from zero through seven.</param>
    internal void Restart(int index)
    {
        const ushort MarkerPrefix = 0xFF00;
        Align();
        _bits = 0;
        var code = (byte)(JpegMarker.DefineRestart0 + index);
        if (_scratch.Length - _length >= sizeof(ushort))
        {
            BinaryPrimitives.WriteUInt16BigEndian(_scratch[_length..], (ushort)(MarkerPrefix | code));
            _length += sizeof(ushort);
            return;
        }

        Append(byte.MaxValue);
        Append(code);
    }

    /// <summary>Completes the scan with one-bit padding and writes its pending bytes.</summary>
    internal void Finish()
    {
        Align();
        Flush();
    }

    /// <summary>Appends up to 32 bits and drains a complete word without overflowing the register.</summary>
    /// <param name="value">The bits to add.</param>
    /// <param name="length">The number of low bits to add.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void WriteBits(uint value, int length)
    {
        _bits = (_bits << length) | value;
        _count += length;
        if (_count < WordBits)
        {
            return;
        }

        _count -= WordBits;
        AppendWord((uint)(_bits >> _count));
    }

    /// <summary>Pads an entropy segment to a byte boundary before a marker.</summary>
    private void Align()
    {
        var padding = -_count & (ByteBits - 1);
        _bits = (_bits << padding) | ((1UL << padding) - 1);
        _count += padding;
        while (_count != 0)
        {
            _count -= ByteBits;
            AppendStuffed((byte)(_bits >> _count));
        }
    }

    /// <summary>Appends four entropy bytes, using a single store when none needs stuffing.</summary>
    /// <param name="word">The entropy bytes from high to low bits.</param>
    private void AppendWord(uint word)
    {
        // A zero byte in the complemented word marks a 0xFF entropy byte.
        var needsStuffing = (unchecked(~word - ByteOnes) & word & ByteHighBits) != 0;
        if (!needsStuffing && _scratch.Length >= sizeof(uint))
        {
            if (_scratch.Length - _length < sizeof(uint))
            {
                Flush();
            }

            BinaryPrimitives.WriteUInt32BigEndian(_scratch[_length..], word);
            _length += sizeof(uint);
            return;
        }

        for (var shift = WordBits - ByteBits; shift >= 0; shift -= ByteBits)
        {
            AppendStuffed((byte)(word >> shift));
        }
    }

    /// <summary>Appends an entropy byte and its required stuffing byte.</summary>
    /// <param name="value">The entropy byte.</param>
    private void AppendStuffed(byte value)
    {
        Append(value);
        if (value == byte.MaxValue)
        {
            Append(0);
        }
    }

    /// <summary>Appends a byte, flushing when the scratch buffer is full.</summary>
    /// <param name="value">The encoded entropy byte or stuffing byte.</param>
    private void Append(byte value)
    {
        if (_length == _scratch.Length)
        {
            Flush();
        }

        _scratch[_length] = value;
        _length++;
    }

    /// <summary>Writes the pending bytes and clears the buffered length.</summary>
    private void Flush()
    {
        if (_length == 0)
        {
            return;
        }

        var output = _destination;
        _scratch[.._length].CopyTo(output.GetSpan(_length));
        output.Advance(_length);
        _length = 0;
    }
}
