// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Decodes MQ binary arithmetic symbols as defined by T.800 Annex C.3.</summary>
internal ref struct Jpeg2000Mq : IJpeg2000SymbolReader
{
    /// <summary>The minimum normalized interval.</summary>
    private const uint Normalized = 0x8000;

    /// <summary>The number of bits in the low portion of the code register.</summary>
    private const int LowBits = 16;

    /// <summary>The high byte shift for an unstuffed byte.</summary>
    private const int ByteShift = 8;

    /// <summary>The number of bits consumed by a stuffed byte.</summary>
    private const int StuffedBits = ByteShift - 1;

    /// <summary>The compressed codeword segment.</summary>
    private readonly ReadOnlySpan<byte> _source;

    /// <summary>The current byte offset.</summary>
    private int _offset;

    /// <summary>The arithmetic interval.</summary>
    private uint _interval;

    /// <summary>The arithmetic code register.</summary>
    private uint _code;

    /// <summary>The remaining available bits from the current byte.</summary>
    private int _bits;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000Mq"/> struct.</summary>
    /// <param name="source">The compressed codeword segment.</param>
    internal Jpeg2000Mq(ReadOnlySpan<byte> source)
    {
        _source = source;
        _interval = Normalized;
        _code = (uint)ByteAt(0) << LowBits;
        LoadByte();
        _code <<= StuffedBits;
        _bits -= StuffedBits;
    }

    /// <summary>Gets the least-probable symbol intervals from Annex C Table C.2.</summary>
    internal static ReadOnlySpan<ushort> Probability =>
    [
        0x5601, 0x3401, 0x1801, 0x0AC1, 0x0521, 0x0221, 0x5601, 0x5401,
        0x4801, 0x3801, 0x3001, 0x2401, 0x1C01, 0x1601, 0x5601, 0x5401,
        0x5101, 0x4801, 0x3801, 0x3401, 0x3001, 0x2801, 0x2401, 0x2201,
        0x1C01, 0x1801, 0x1601, 0x1401, 0x1201, 0x1101, 0x0AC1, 0x09C1,
        0x08A1, 0x0521, 0x0441, 0x02A1, 0x0221, 0x0141, 0x0111, 0x0085,
        0x0049, 0x0025, 0x0015, 0x0009, 0x0005, 0x0001, 0x5601
    ];

    /// <summary>Gets the next state bits after a most-probable event.</summary>
    internal static ReadOnlySpan<byte> MoreProbableSymbolStates =>
    [
        0x02, 0x04, 0x06, 0x08, 0x0A, 0x4C, 0x0E, 0x10, 0x12, 0x14, 0x16, 0x18, 0x1A, 0x3A, 0x1E, 0x20,
        0x22, 0x24, 0x26, 0x28, 0x2A, 0x2C, 0x2E, 0x30, 0x32, 0x34, 0x36, 0x38, 0x3A, 0x3C, 0x3E, 0x40,
        0x42, 0x44, 0x46, 0x48, 0x4A, 0x4C, 0x4E, 0x50, 0x52, 0x54, 0x56, 0x58, 0x5A, 0x5A, 0x5C
    ];

    /// <summary>Gets the next state bits and sense change after a least-probable event.</summary>
    internal static ReadOnlySpan<byte> LessProbableSymbolStates =>
    [
        0x03, 0x0C, 0x12, 0x18, 0x3A, 0x42, 0x0D, 0x1C, 0x1C, 0x1C, 0x22, 0x24, 0x28, 0x2A, 0x1D, 0x1C,
        0x1E, 0x20, 0x22, 0x24, 0x26, 0x26, 0x28, 0x2A, 0x2C, 0x2E, 0x30, 0x32, 0x34, 0x36, 0x38, 0x3A,
        0x3C, 0x3E, 0x40, 0x42, 0x44, 0x46, 0x48, 0x4A, 0x4C, 0x4E, 0x50, 0x52, 0x54, 0x56, 0x5C
    ];

    /// <summary>Gets whether the reader reached the synthesized suffix at the segment boundary.</summary>
    internal readonly bool IsPadding => _offset >= _source.Length;

    /// <summary>Reads one symbol and updates its context state and MPS sense.</summary>
    /// <param name="context">The packed state index and most probable symbol.</param>
    /// <returns>The decoded bit.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int Read(ref byte context)
    {
        var state = context >> 1;
        var moreProbableSymbol = context & 1;
        uint probabilityEstimate = Probability[state];
        var rest = _interval - probabilityEstimate;
        bool leastProbable;
        if ((_code >> LowBits) < probabilityEstimate)
        {
            _interval = probabilityEstimate;
            leastProbable = rest >= probabilityEstimate;
        }
        else
        {
            _code -= probabilityEstimate << LowBits;
            _interval = rest;
            if (rest >= Normalized)
            {
                return moreProbableSymbol;
            }

            leastProbable = rest < probabilityEstimate;
        }

        context = (byte)((leastProbable ? LessProbableSymbolStates[state] : MoreProbableSymbolStates[state]) ^ moreProbableSymbol);
        Normalize();
        return leastProbable ? moreProbableSymbol ^ 1 : moreProbableSymbol;
    }

    /// <inheritdoc/>
    readonly bool IJpeg2000SymbolReader.IsRaw => false;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    int IJpeg2000SymbolReader.Read(ref byte context) => Read(ref context);

    /// <summary>Fills the low register as needed until the interval is normalized (T.800 C.3.3–4).</summary>
    private void Normalize()
    {
        do
        {
            if (_bits == 0)
            {
                LoadByte();
            }

            _interval <<= 1;
            _code <<= 1;
            _bits--;
        }
        while (_interval < Normalized);
    }

    /// <summary>Compensates for the stuffed bit following an FF byte.</summary>
    private void LoadByte()
    {
        var next = ByteAt(_offset + 1);
        if (ByteAt(_offset) != 0xFF)
        {
            _offset++;
            _code += (uint)next << ByteShift;
            _bits = ByteShift;
            return;
        }

        if (next > 0x8F)
        {
            // Distinguish an appended FF marker from bytes already present in the segment.
            if (_offset == _source.Length - 1)
            {
                _offset++;
            }

            _code += 0xFF00;
            _bits = ByteShift;
            return;
        }

        _offset++;
        _code += (uint)next << (ByteShift + 1);
        _bits = StuffedBits;
    }

    /// <summary>Reads an input byte, padding completed codeword segments as required by D.4.1.</summary>
    /// <param name="offset">The byte position.</param>
    /// <returns>The byte at that position or FF padding.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly byte ByteAt(int offset) => offset < _source.Length ? _source[offset] : byte.MaxValue;
}
