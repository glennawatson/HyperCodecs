// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images;

/// <summary>Packs consecutive fax codewords into the buffer writer without per-row byte padding.</summary>
/// <typeparam name="TWriter">The coded payload writer.</typeparam>
/// <param name="destination">The output positioned at the start of the fax block.</param>
/// <param name="leastSignificantBitFirst">Whether to reverse the bits in each output byte.</param>
/// <param name="cancellationToken">Cancels committing output buffers.</param>
internal ref struct FaxBitOutput<TWriter>(TWriter destination, bool leastSignificantBitFirst, CancellationToken cancellationToken)
    where TWriter : IBufferWriter<byte>, allows ref struct
{
    /// <summary>The line delimiter of T.4 section 4.1.2, prefixed by its length marker.</summary>
    internal const ushort EndOfLine = 0b1_0000_0000_0001;

    /// <summary>Bounds the work of reversing each batch of complete bytes.</summary>
    private const int MaximumBatchBytes = 16_384;

    /// <summary>The coded payload sink.</summary>
    private TWriter _destination = destination;

    /// <summary>The current writable span supplied by the destination.</summary>
    private Span<byte> _span;

    /// <summary>The number of complete bytes waiting to be committed.</summary>
    private int _written;

    /// <summary>The complete bytes already passed to the output.</summary>
    private long _committed;

    /// <summary>The bit register with pending bits in its least significant positions.</summary>
    private uint _bits;

    /// <summary>The number of pending bits in the register.</summary>
    private int _count;

    /// <summary>Gets the number of complete bytes, including those still in the active output span.</summary>
    internal readonly long CompleteBytes => _committed + _written;

    /// <summary>Gets the destination with any changes made while reserving and committing output.</summary>
    internal readonly TWriter Destination => _destination;

    /// <summary>Writes a fax codeword and emits each complete byte in order.</summary>
    /// <param name="code">A codeword preceded by a single length marker bit.</param>
    internal void Write(ushort code)
    {
        var length = BitOperations.Log2(code);
        _bits = (_bits << length) | (uint)(code ^ (1 << length));
        _count += length;
        while (_count >= FaxBits.BitsPerByte)
        {
            _count -= FaxBits.BitsPerByte;
            Append((byte)(_bits >> _count));
        }
    }

    /// <summary>Appends enough zero fill for the given number of following bits to end on a byte boundary.</summary>
    /// <param name="followingBits">The number of bits to be written after the fill.</param>
    internal void AlignAfter(int followingBits)
    {
        var fill = -(_count + followingBits) & FaxBits.ByteMask;
        if (fill != 0)
        {
            Write((ushort)(1 << fill));
        }
    }

    /// <summary>Commits the block with zero padding up to the next byte boundary.</summary>
    internal void Finish()
    {
        if (_count != 0)
        {
            Append((byte)(_bits << (FaxBits.BitsPerByte - _count)));
        }

        Commit();
    }

    /// <summary>Gets the next bounded batch from a writer that may update its state when reserving.</summary>
    /// <param name="writer">The current payload writer.</param>
    /// <returns>The writable output window.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Span<byte> Reserve(scoped ref TWriter writer)
    {
        var available = writer.GetSpan(1);
        return available[..Math.Min(available.Length, MaximumBatchBytes)];
    }

    /// <summary>Places an encoded byte in the current output span, obtaining a new span when needed.</summary>
    /// <param name="value">The next encoded byte.</param>
    private void Append(byte value)
    {
        if (_written == _span.Length)
        {
            Refill();
        }

        _span[_written] = value;
        _written++;
    }

    /// <summary>Commits complete bytes before obtaining more space from the writer.</summary>
    private void Refill()
    {
        if (_written != 0)
        {
            Commit();
        }

        _span = Reserve(ref _destination);
    }

    /// <summary>Applies the requested byte fill order to the complete bytes and commits them.</summary>
    private void Commit()
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (leastSignificantBitFirst)
        {
            FaxByteOrder.Reverse(_span[.._written]);
        }

        _destination.Advance(_written);
        _committed += _written;
        _written = 0;
    }
}
