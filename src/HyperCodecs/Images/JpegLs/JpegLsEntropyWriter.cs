// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.JpegLs;

/// <summary>Writes T.87 scan bits with a stuffed zero bit after each FF data byte.</summary>
/// <param name="destination">The writer positioned after the scan header.</param>
/// <param name="scratch">Space for batching coded bytes.</param>
internal ref struct JpegLsEntropyWriter(IBufferWriter<byte> destination, Span<byte> scratch)
{
    /// <summary>The number of usable bits in a byte without a stuffed bit.</summary>
    private const int ByteBits = 8;

    /// <summary>The number of usable bits following an FF data byte.</summary>
    private const int StuffedByteBits = ByteBits - 1;

    /// <summary>The buffered bytes not yet advanced in the output writer.</summary>
    private readonly Span<byte> _scratch = scratch;

    /// <summary>The register containing the pending bits in its low positions.</summary>
    private ulong _bits;

    /// <summary>The number of pending bits in the register.</summary>
    private int _count;

    /// <summary>The number of data bits that fit in the next byte.</summary>
    private int _width = ByteBits;

    /// <summary>The number of bytes in the scratch buffer.</summary>
    private int _length;

    /// <summary>Writes one mapped error in the limited length Golomb code from T.87 A.5.3.</summary>
    /// <param name="mapped">The nonnegative mapped error.</param>
    /// <param name="order">The Golomb remainder width.</param>
    /// <param name="limit">The maximum code length.</param>
    /// <param name="residualBits">The fixed width in escape mode.</param>
    internal void WriteMappedResidual(int mapped, int order, int limit, int residualBits)
    {
        var quotient = mapped >> order;
        if (quotient < limit - residualBits - 1)
        {
            var delimiter = 1U << order;
            WriteBits(delimiter | ((uint)mapped & (delimiter - 1)), quotient + order + 1);
            return;
        }

        WriteBits((1U << residualBits) | (uint)(mapped - 1), limit);
    }

    /// <summary>Appends a field whose bits are right aligned in the value.</summary>
    /// <param name="value">The field value, excluding padding or stuffing.</param>
    /// <param name="count">The number of bits in the field.</param>
    internal void WriteBits(uint value, int count)
    {
        _bits = (_bits << count) | value;
        _count += count;
        while (_count >= _width)
        {
            _count -= _width;
            var next = (byte)((_bits >> _count) & ((1UL << _width) - 1));
            Append(next);
            _width = next == JpegLsMarkers.Prefix ? StuffedByteBits : ByteBits;
        }
    }

    /// <summary>Completes the scan with zero padding and writes the pending bytes.</summary>
    internal void Finish()
    {
        if (_count != 0 || _width == StuffedByteBits)
        {
            WriteBits(0, _width - _count);
        }

        Flush();
    }

    /// <summary>Batches one output byte.</summary>
    /// <param name="value">The complete coded byte.</param>
    private void Append(byte value)
    {
        if (_length == _scratch.Length)
        {
            Flush();
        }

        _scratch[_length] = value;
        _length++;
    }

    /// <summary>Advances the writer by the pending output length.</summary>
    private void Flush()
    {
        if (_length == 0)
        {
            return;
        }

        destination.Write(_scratch[.._length]);
        _length = 0;
    }
}
