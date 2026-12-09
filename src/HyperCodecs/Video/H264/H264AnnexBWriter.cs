// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.H264;

/// <summary>Writes complete H.264 NAL units without buffering an entire raw byte sequence payload.</summary>
internal ref struct H264AnnexBWriter
{
    /// <summary>The number of bits in one byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The reference indication used for parameter sets and the IDR slice.</summary>
    private const byte ReferenceHeaderBits = 0x60;

    /// <summary>The two consecutive zeros that can require an emulation prevention byte.</summary>
    private const int EscapeZeros = 2;

    /// <summary>The emulation prevention byte and largest byte requiring it after two zeros.</summary>
    private const byte EscapeByte = 3;

    /// <summary>The output receiving the escaped byte stream.</summary>
    private readonly IBufferWriter<byte> _destination;

    /// <summary>The low end holds the partial byte.</summary>
    private uint _bits;

    /// <summary>The number of bits held in the partial byte.</summary>
    private int _bitCount;

    /// <summary>The zero bytes at the end of the encoded payload so far.</summary>
    private int _zeros;

    /// <summary>Initializes a new instance of the <see cref="H264AnnexBWriter"/> struct.</summary>
    /// <param name="destination">Receives the encoded byte stream.</param>
    internal H264AnnexBWriter(IBufferWriter<byte> destination) => _destination = destination;

    /// <summary>Starts a reference NAL unit with the zero byte and start code of H.264 Annex B.1.1.</summary>
    /// <param name="type">The NAL unit type.</param>
    internal void StartNetworkAbstractionLayer(int type)
    {
        var header = _destination.GetSpan(sizeof(uint) + 1);
        BinaryPrimitives.WriteUInt32BigEndian(header, 1);
        header[sizeof(uint)] = (byte)(ReferenceHeaderBits | type);
        _destination.Advance(sizeof(uint) + 1);
        _zeros = 0;
    }

    /// <summary>Appends a single syntax flag.</summary>
    /// <param name="value">The flag.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void WriteFlag(bool value) => WriteBits(value ? 1U : 0U, 1);

    /// <summary>Appends an unsigned Exp-Golomb code as specified by H.264 §9.1.</summary>
    /// <param name="value">The syntax element's value.</param>
    internal void WriteUnsigned(int value)
    {
        var code = (uint)value + 1;
        var prefix = BitOperations.Log2(code);
        WriteBits(code, prefix + prefix + 1);
    }

    /// <summary>Appends an unsigned fixed-width syntax element.</summary>
    /// <param name="value">The value, in the low bits.</param>
    /// <param name="count">The bit width.</param>
    internal void WriteBits(uint value, int count)
    {
        _bits = (_bits << count) | value;
        _bitCount += count;
        while (_bitCount >= ByteBits)
        {
            _bitCount -= ByteBits;
            WriteByte((byte)(_bits >> _bitCount));
        }
    }

    /// <summary>Writes rbsp_trailing_bits as specified by H.264 §7.3.2.11.</summary>
    internal void FinishRawByteSequencePayload()
    {
        var remaining = ByteBits - _bitCount;
        WriteBits(1U << (remaining - 1), remaining);
    }

    /// <summary>Writes zero bits up to the next byte boundary.</summary>
    internal void Align()
    {
        if (_bitCount != 0)
        {
            WriteBits(0, ByteBits - _bitCount);
        }
    }

    /// <summary>Appends a nonempty byte-aligned portion of the raw payload.</summary>
    /// <param name="source">The bytes before emulation prevention.</param>
    internal void WriteBytes(scoped ReadOnlySpan<byte> source)
    {
        var output = _destination.GetSpan(source.Length + (source.Length / EscapeZeros) + 1);
        if ((_zeros == 0 || source[0] > EscapeByte) && source.IndexOf("\0\0"u8) < 0)
        {
            // IndexOf and CopyTo move whole vectors on supported runtimes.
            source.CopyTo(output);
            _zeros = source[^1] == 0 ? 1 : 0;
            _destination.Advance(source.Length);
            return;
        }

        _destination.Advance(Escape(source, output));
    }

    /// <summary>Appends a byte, adding emulation prevention according to H.264 §7.4.1 when required.</summary>
    /// <param name="value">The completed byte.</param>
    private void WriteByte(byte value)
    {
        var written = 0;
        var output = _destination.GetSpan(EscapeZeros);
        if (_zeros == EscapeZeros && value <= EscapeByte)
        {
            output[written] = EscapeByte;
            _zeros = 0;
            written++;
        }

        output[written] = value;
        _zeros = value == 0 ? _zeros + 1 : 0;
        _destination.Advance(written + 1);
    }

    /// <summary>Escapes a portion in which a zero run could imitate a start code.</summary>
    /// <param name="source">The raw bytes.</param>
    /// <param name="output">Receives the escaped bytes.</param>
    /// <returns>The encoded byte count.</returns>
    private int Escape(scoped ReadOnlySpan<byte> source, scoped Span<byte> output)
    {
        var zeros = _zeros;
        var written = 0;
        foreach (var value in source)
        {
            if (zeros == EscapeZeros && value <= EscapeByte)
            {
                output[written] = EscapeByte;
                zeros = 0;
                written++;
            }

            output[written] = value;
            zeros = value == 0 ? zeros + 1 : 0;
            written++;
        }

        _zeros = zeros;
        return written;
    }
}
