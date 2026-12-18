// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Reads raw propagation and refinement symbols with byte stuffing (T.800 D.6).</summary>
/// <param name="source">The complete bypass codeword segment.</param>
internal ref struct Jpeg2000RawSymbols(ReadOnlySpan<byte> source) : IJpeg2000SymbolReader
{
    /// <summary>The number of bits in an unstuffed source byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The remaining encoded symbols.</summary>
    private ReadOnlySpan<byte> _remaining = source;

    /// <summary>The last byte loaded into the bit buffer.</summary>
    private byte _current;

    /// <summary>The number of unconsumed bits.</summary>
    private int _bits;

    /// <inheritdoc/>
    readonly bool IJpeg2000SymbolReader.IsRaw => true;

    /// <inheritdoc/>
    int IJpeg2000SymbolReader.Read(ref byte context)
    {
        if (_bits == 0)
        {
            Load();
        }

        _bits--;
        return (_current >> _bits) & 1;
    }

    /// <summary>Loads a byte and removes the stuffed high bit following an FF value.</summary>
    /// <exception cref="InvalidDataException">An encoded stuffed bit is nonzero.</exception>
    private void Load()
    {
        _bits = _current == byte.MaxValue ? ByteBits - 1 : ByteBits;
        if (_remaining.IsEmpty)
        {
            // A bypass segment may omit a suffix of one bits when predictable termination is off.
            _current = byte.MaxValue;
            return;
        }

        _current = _remaining[0];
        _remaining = _remaining[1..];
        if (_bits != ByteBits && (_current >> _bits) != 0)
        {
            throw new InvalidDataException("Invalid JPEG 2000 raw codeword stuffing.");
        }
    }
}
