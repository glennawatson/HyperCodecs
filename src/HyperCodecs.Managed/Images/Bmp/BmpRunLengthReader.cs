// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Bmp;

/// <summary>Checks BI_RLE4 and BI_RLE8 commands without choosing an output pixel format.</summary>
internal ref struct BmpRunLengthReader
{
    /// <summary>The byte count of a command or of the operands of a delta.</summary>
    private const int PairLength = 2;

    /// <summary>The escape code that offsets the current position.</summary>
    private const byte Delta = 2;

    /// <summary>The extent of the bottom-up raster.</summary>
    private readonly ImageSize _size;

    /// <summary>Whether absolute runs store two samples per byte.</summary>
    private readonly bool _packed;

    /// <summary>The remaining compressed pixel bytes.</summary>
    private ReadOnlySpan<byte> _source;

    /// <summary>The current column.</summary>
    private int _column;

    /// <summary>The current bottom-up scanline.</summary>
    private int _row;

    /// <summary>Initializes a new instance of the <see cref="BmpRunLengthReader"/> struct.</summary>
    /// <param name="source">The compressed pixel payload.</param>
    /// <param name="size">The extent of the destination raster.</param>
    /// <param name="packed">Whether the bitmap uses four-bit indices.</param>
    internal BmpRunLengthReader(ReadOnlySpan<byte> source, ImageSize size, bool packed)
    {
        _source = source;
        _size = size;
        _packed = packed;
    }

    /// <summary>Reads one checked run or consumes the end-of-bitmap escape.</summary>
    /// <param name="run">Receives the next run if one is present.</param>
    /// <param name="cancellationToken">Cancels command parsing.</param>
    /// <returns>Whether there is another run.</returns>
    /// <exception cref="InvalidDataException">The stream is missing its end marker or a run exceeds the raster.</exception>
    internal bool TryRead(out BmpRunLengthRun run, CancellationToken cancellationToken)
    {
        while (_source.Length >= PairLength)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = _source[0];
            var value = _source[1];
            _source = _source[PairLength..];
            if (length == 0 && value <= Delta)
            {
                if (value == 1)
                {
                    run = default;
                    return false;
                }

                Move(value);
                continue;
            }

            var count = length == 0 ? value : length;
            if (_row >= _size.Height || count > _size.Width - _column)
            {
                throw new InvalidDataException("A BMP run crosses the image boundary.");
            }

            run = new(_column, _size.Height - 1 - _row, count, value, length == 0 ? ReadLiteral(count) : []);
            _column += count;
            return true;
        }

        throw new InvalidDataException("The BMP end-of-bitmap escape is missing.");
    }

    /// <summary>Moves to the next scanline or consumes a delta offset.</summary>
    /// <param name="value">The escape code.</param>
    /// <exception cref="InvalidDataException">The cursor move is truncated or outside the raster.</exception>
    private void Move(byte value)
    {
        if (value == 0 && _row < _size.Height)
        {
            _column = 0;
            _row++;
            return;
        }

        if (value != Delta || _source.Length < PairLength || _source[0] > _size.Width - _column || _source[1] >= _size.Height - _row)
        {
            throw new InvalidDataException("A BMP run-length cursor move falls outside the image.");
        }

        _column += _source[0];
        _row += _source[1];
        _source = _source[PairLength..];
    }

    /// <summary>Reads an absolute run and skips its word alignment byte.</summary>
    /// <param name="count">The number of indices.</param>
    /// <returns>The run payload, excluding the alignment byte.</returns>
    /// <exception cref="InvalidDataException">The run or its alignment byte is truncated.</exception>
    private ReadOnlySpan<byte> ReadLiteral(int count)
    {
        var bytes = _packed ? (count + 1) / BmpRows.NibblesPerByte : count;
        var padded = bytes + (bytes & 1);
        if (padded > _source.Length)
        {
            throw new InvalidDataException("The BMP absolute run is truncated.");
        }

        var literal = _source[..bytes];
        _source = _source[padded..];
        return literal;
    }
}
