// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images;

/// <summary>Tracks the next changing elements as coding moves left to right.</summary>
internal ref struct FaxReferenceLine
{
    /// <summary>The preceding scan line, or empty for the imaginary white row.</summary>
    private readonly ReadOnlySpan<byte> _row;

    /// <summary>The position of the imaginary changing element after the last column.</summary>
    private readonly int _width;

    /// <summary>Whether a set bit represents black in the packed reference.</summary>
    private readonly bool _blackIsOne;

    /// <summary>Cancels reference-line searches.</summary>
    private readonly CancellationToken _cancellationToken;

    /// <summary>The first pending change, initially the imaginary white element before the row.</summary>
    private int _first = -1;

    /// <summary>The second pending change, or -1 when it has not been needed.</summary>
    private int _second = -1;

    /// <summary>The third pending change, or -1 when it has not been needed.</summary>
    private int _third = -1;

    /// <summary>Whether the first pending changing element enters a black run.</summary>
    private bool _firstIntoBlack;

    /// <summary>Initializes a new instance of the <see cref="FaxReferenceLine"/> struct.</summary>
    /// <param name="row">The preceding packed row, or empty for an entirely white row.</param>
    /// <param name="width">The number of columns in the block.</param>
    /// <param name="cancellationToken">Cancels reference-line searches.</param>
    internal FaxReferenceLine(ReadOnlySpan<byte> row, int width, CancellationToken cancellationToken)
        : this(row, width, true, cancellationToken)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="FaxReferenceLine"/> struct with a specified bit polarity.</summary>
    /// <param name="row">The preceding packed row, or empty for an entirely white row.</param>
    /// <param name="width">The number of columns in the block.</param>
    /// <param name="blackIsOne">Whether a set bit represents black.</param>
    /// <param name="cancellationToken">Cancels reference-line searches.</param>
    internal FaxReferenceLine(ReadOnlySpan<byte> row, int width, bool blackIsOne, CancellationToken cancellationToken)
    {
        _row = row;
        _width = width;
        _blackIsOne = blackIsOne;
        _cancellationToken = cancellationToken;
    }

    /// <summary>Finds b1 without scanning b2 for T.6 vertical mode (2.2.3.2).</summary>
    /// <param name="position">The current coding position, or -1 at the start of a scan line.</param>
    /// <param name="black">Whether the next coding run is black.</param>
    /// <returns>The first opposite-color change or the end of the line.</returns>
    internal int GetFirstChange(int position, bool black)
    {
        AdvancePast(position);
        return _firstIntoBlack != black ? _first : ReadSecond();
    }

    /// <summary>Finds the reference run of opposite color to the right of the coding position.</summary>
    /// <param name="position">The current coding position, or -1 at the start of a scan line.</param>
    /// <param name="black">Whether the next coding run is black.</param>
    /// <returns>The two changing elements, using the end of the line for missing elements.</returns>
    internal FaxChanges GetChanges(int position, bool black)
    {
        AdvancePast(position);
        var second = ReadSecond();
        if (_firstIntoBlack != black)
        {
            return new(_first, second);
        }

        if (_third < 0)
        {
            _third = FindAfter(second, !_firstIntoBlack);
        }

        return new(second, _third);
    }

    /// <summary>Discards changes at or to the left of the coding position.</summary>
    /// <param name="position">The current coding position.</param>
    private void AdvancePast(int position)
    {
        while (_first <= position && _first < _width)
        {
            _first = ReadSecond();
            _second = _third;
            _third = -1;
            _firstIntoBlack = !_firstIntoBlack;
        }
    }

    /// <summary>Looks ahead without discarding the first pending change on a color mismatch.</summary>
    /// <returns>The second pending change or the end of the line.</returns>
    private int ReadSecond()
    {
        if (_second < 0)
        {
            _second = FindAfter(_first, _firstIntoBlack);
        }

        return _second;
    }

    /// <summary>Scans past the run following a known change.</summary>
    /// <param name="position">The start of the run, or -1 for the imaginary white element.</param>
    /// <param name="black">Whether the run is black.</param>
    /// <returns>The position after the run, capped at the row width.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly int FindAfter(int position, bool black) =>
        FaxSampleChanges.Find(_row, _width, Math.Max(position, 0), black == _blackIsOne, _cancellationToken);
}
