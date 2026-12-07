// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.SunRaster;

/// <summary>Expands Sun rasterfile byte runs, retaining the remainder of a run at a row boundary.</summary>
internal ref struct SunRasterByteRuns
{
    /// <summary>The marker for an escaped literal or a repeated byte.</summary>
    private const byte Escape = 0x80;

    /// <summary>The size of an escape followed by a nonzero count and a value.</summary>
    private const int RunBytes = 3;

    /// <summary>The encoded data not yet read.</summary>
    private ReadOnlySpan<byte> _source;

    /// <summary>The bytes pending from the current run.</summary>
    private int _count;

    /// <summary>The value of each byte of the current run.</summary>
    private byte _value;

    /// <summary>Initializes a new instance of the <see cref="SunRasterByteRuns"/> struct.</summary>
    /// <param name="source">The declared encoded raster bytes.</param>
    internal SunRasterByteRuns(ReadOnlySpan<byte> source) => _source = source;

    /// <summary>Gets a value indicating whether all declared bytes and runs have been consumed.</summary>
    internal readonly bool IsComplete => _source.IsEmpty && _count == 0;

    /// <summary>Fills a complete stored row, including its alignment padding.</summary>
    /// <param name="row">The row scratch buffer.</param>
    /// <param name="cancellationToken">Cancels row expansion.</param>
    internal void ReadRow(scoped Span<byte> row, CancellationToken cancellationToken)
    {
        while (!row.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_count == 0)
            {
                row = row[CopyLiterals(row)..];
                if (row.IsEmpty)
                {
                    return;
                }

                ReadEscape();
            }

            var count = Math.Min(_count, row.Length);
            row[..count].Fill(_value);
            row = row[count..];
            _count -= count;
        }
    }

    /// <summary>Copies literal bytes up to the next escape or the end of the row.</summary>
    /// <param name="row">The remaining output bytes.</param>
    /// <returns>The number of literal bytes copied.</returns>
    private int CopyLiterals(scoped Span<byte> row)
    {
        var window = _source[..Math.Min(_source.Length, row.Length)];
        var escapeIndex = window.IndexOf(Escape);
        var count = escapeIndex < 0 ? window.Length : escapeIndex;
        window[..count].CopyTo(row);
        _source = _source[count..];
        return count;
    }

    /// <summary>Reads an escaped literal or the value and length of a run.</summary>
    /// <exception cref="InvalidDataException">The encoded data ends within an escape sequence.</exception>
    private void ReadEscape()
    {
        if (_source.Length < sizeof(ushort))
        {
            throw new InvalidDataException("Truncated Sun rasterfile byte escape.");
        }

        _count = _source[1] + 1;
        if (_count == 1)
        {
            _value = Escape;
            _source = _source[sizeof(ushort)..];
            return;
        }

        if (_source.Length < RunBytes)
        {
            throw new InvalidDataException("Truncated Sun rasterfile byte run.");
        }

        _value = _source[RunBytes - 1];
        _source = _source[RunBytes..];
    }
}
