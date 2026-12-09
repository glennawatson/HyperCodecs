// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Video.Ffv1;

/// <summary>Streams a Rice payload in bounded batches, extending the slice length and parity.</summary>
internal ref struct Ffv1RiceBitWriter
{
    /// <summary>The final slice destination.</summary>
    private readonly IBufferWriter<byte> _destination;

    /// <summary>The size of the staging buffer, a multiple of a packed word.</summary>
    private readonly int _capacity;

    /// <summary>The buffered bitstream.</summary>
    private MostSignificantBitWriter _bits;

    /// <summary>Initializes a new instance of the <see cref="Ffv1RiceBitWriter"/> struct.</summary>
    /// <param name="destination">The destination following the arithmetic slice header.</param>
    /// <param name="buffer">The word-sized staging storage.</param>
    /// <param name="priorLength">The arithmetic header's byte length.</param>
    /// <param name="priorParity">The uncomplemented arithmetic header CRC.</param>
    internal Ffv1RiceBitWriter(IBufferWriter<byte> destination, Span<byte> buffer, int priorLength, uint priorParity)
    {
        _destination = destination;
        _capacity = buffer.Length;
        _bits = new(buffer);
        WrittenCount = priorLength;
        Parity = priorParity;
    }

    /// <summary>Gets the number of emitted bytes, including the arithmetic header.</summary>
    internal int WrittenCount { get; private set; }

    /// <summary>Gets the uncomplemented CRC of those bytes.</summary>
    internal uint Parity { get; private set; }

    /// <summary>Appends one code, flushing any full staging buffer first.</summary>
    /// <param name="code">The right-aligned code.</param>
    /// <param name="length">The number of bits in the code.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Write(uint code, int length)
    {
        if (_bits.WrittenCount == _capacity)
        {
            Drain();
        }

        _bits.Write(code, length);
    }

    /// <summary>Pads the partial byte under RFC 9043 §4.5 and emits the pending bytes.</summary>
    internal void Finish()
    {
        if (_bits.WrittenCount == _capacity)
        {
            Drain();
        }

        _ = _bits.Complete();
        Drain();
    }

    /// <summary>Emits complete bytes, leaving any fractional word in the bit packer.</summary>
    private void Drain()
    {
        var bytes = _bits.WrittenSpan;
        _destination.Write(bytes);
        Parity = Ffv1Parity.Append(bytes, Parity);
        WrittenCount += bytes.Length;
        _bits.ResetOutput();
    }
}
