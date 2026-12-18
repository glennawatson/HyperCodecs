// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Recovers and decodes the run-length stream used for zero contexts (T.814 7.1.3 and 7.3.3).</summary>
/// <param name="suffix">The bounded adaptive run length and variable length code suffix, including its packed length at the end.</param>
internal ref struct Jpeg2000HighThroughputAdaptiveRunLengthSymbols(ReadOnlySpan<byte> suffix)
{
    /// <summary>The unread suffix ending in the two length bytes.</summary>
    private ReadOnlySpan<byte> _source = suffix;

    /// <summary>The state selecting the length of a run code.</summary>
    private int _state;

    /// <summary>The queued zero symbols, followed by the optional one symbol.</summary>
    private int _run;

    /// <summary>Whether the queued run ends with a one symbol.</summary>
    private bool _one;

    /// <summary>The remaining bits in the imported byte.</summary>
    private int _bits;

    /// <summary>The last full byte, retained to determine stuffing.</summary>
    private int _current;

    /// <summary>Gets the exponents for each state in T.814 Table 2.</summary>
    private static ReadOnlySpan<byte> Exponents => [0x00, 0x00, 0x00, 0x01, 0x01, 0x01, 0x02, 0x02, 0x02, 0x03, 0x03, 0x04, 0x05];

    /// <summary>Gets the next adaptive run length symbol from the current run or a new code.</summary>
    /// <returns>Whether a significant zero-context quad or special residual pair follows.</returns>
    internal bool Read()
    {
        if (_run == 0 && !_one)
        {
            ReadRun();
        }

        if (_run != 0)
        {
            _run--;
            return false;
        }

        _one = false;
        return true;
    }

    /// <summary>Reads a complete or shortened zero run and updates the adaptive run length exponent state.</summary>
    private void ReadRun()
    {
        var exponent = Exponents[_state];
        if (ReadBit() != 0)
        {
            _run = 1 << exponent;
            _state = Math.Min(Exponents.Length - 1, _state + 1);
            return;
        }

        for (var index = 0; index < exponent; index++)
        {
            _run = (_run << 1) | ReadBit();
        }

        _state = Math.Max(0, _state - 1);
        _one = true;
    }

    /// <summary>Imports a big-endian bit from the suffix with the length bits replaced by ones.</summary>
    /// <returns>One bit of the run code.</returns>
    private int ReadBit()
    {
        if (_bits == 0)
        {
            const int Width = Jpeg2000SamplePrecision.ByteBits;
            _bits = _current == byte.MaxValue ? Width - 1 : Width;
            _current = _source.Length switch
            {
                0 or 1 => byte.MaxValue,
                sizeof(ushort) => _source[0] | Jpeg2000HighThroughputQuadCodes.QuadMask,
                _ => _source[0],
            };
            _source = _source.IsEmpty ? [] : _source[1..];
        }

        _bits--;
        return (_current >> _bits) & 1;
    }
}
