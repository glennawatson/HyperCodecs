// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>Writes a packed scan line in order, without reading unwritten samples.</summary>
internal ref struct FaxScanLine
{
    /// <summary>The packed output row.</summary>
    private readonly Span<byte> _row;

    /// <summary>The number of samples, excluding padding.</summary>
    private readonly int _width;

    /// <summary>Whether a set sample bit represents black.</summary>
    private readonly bool _blackIsOne;

    /// <summary>The position after the last written sample.</summary>
    private int _position;

    /// <summary>Whether a changing element or any samples precede the current position.</summary>
    private bool _started;

    /// <summary>Initializes a new instance of the <see cref="FaxScanLine"/> struct.</summary>
    /// <param name="row">The packed output row.</param>
    /// <param name="width">The number of samples.</param>
    internal FaxScanLine(Span<byte> row, int width)
        : this(row, width, true)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="FaxScanLine"/> struct with the requested bit polarity.</summary>
    /// <param name="row">The packed output row.</param>
    /// <param name="width">The number of samples.</param>
    /// <param name="blackIsOne">Whether one should represent a black sample.</param>
    internal FaxScanLine(Span<byte> row, int width, bool blackIsOne)
    {
        _row = row;
        _width = width;
        _blackIsOne = blackIsOne;
    }

    /// <summary>Gets or sets whether the next run is black.</summary>
    internal bool Black { get; set; }

    /// <summary>Gets the number of unwritten samples.</summary>
    internal readonly int Remaining => _width - _position;

    /// <summary>Gets the position used to search for changing elements on the reference line.</summary>
    internal readonly int ReferencePosition => _started ? _position : -1;

    /// <summary>Writes a run and changes the coding color.</summary>
    /// <param name="length">The number of samples.</param>
    internal void WriteRun(int length)
    {
        WriteSamples(length, Black);
        _started = true;
        Black = !Black;
    }

    /// <summary>Writes the current run up to a changing element.</summary>
    /// <param name="position">The exclusive end column.</param>
    /// <returns>Whether the change lies in the remainder of the scan line.</returns>
    internal bool TryWriteUntil(long position)
    {
        if (position < _position || position > _width)
        {
            return false;
        }

        WriteSamples((int)position - _position, Black);
        _started = true;
        return true;
    }

    /// <summary>Writes samples without changing the coding color.</summary>
    /// <param name="length">The number of samples, bounded by the remaining columns.</param>
    /// <param name="black">Whether the samples are black.</param>
    internal void WriteSamples(int length, bool black)
    {
        if (length == 0)
        {
            return;
        }

        var end = _position + length;
        FillRun(_row, _position, end, black == _blackIsOne ? byte.MaxValue : (byte)0);
        _position = end;
        _started = true;
    }

    /// <summary>Writes a run, preserving its already written prefix and clearing unused tail bits.</summary>
    /// <param name="row">The packed output row.</param>
    /// <param name="start">The first sample to write.</param>
    /// <param name="end">The exclusive end of the run.</param>
    /// <param name="value">A byte containing eight copies of the sample bit.</param>
    private static void FillRun(Span<byte> row, int start, int end, byte value)
    {
        var firstByte = start / FaxBits.BitsPerByte;
        var pastFullBytes = end / FaxBits.BitsPerByte;
        var firstBit = start & FaxBits.ByteMask;
        var tailBits = end & FaxBits.ByteMask;
        var tail = (byte)(value & (byte.MaxValue << (FaxBits.BitsPerByte - tailBits)));
        if (firstByte == pastFullBytes)
        {
            var leading = byte.MaxValue >> firstBit;
            var beforeRun = firstBit == 0 ? 0 : row[firstByte] & ~leading;
            row[firstByte] = (byte)(beforeRun | (tail & leading));
            return;
        }

        if (firstBit != 0)
        {
            var leading = byte.MaxValue >> firstBit;
            row[firstByte] = (byte)((row[firstByte] & ~leading) | (value & leading));
            firstByte++;
        }

        row[firstByte..pastFullBytes].Fill(value);
        if (tailBits != 0)
        {
            row[pastFullBytes] = tail;
        }
    }
}
