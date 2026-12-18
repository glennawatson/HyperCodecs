// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tga;

/// <summary>Reads raw samples and run-length packets across storage-order scanlines.</summary>
internal ref struct TgaPackets
{
    /// <summary>The packet header bit marking a single repeated sample.</summary>
    private const int RepeatFlag = 0x80;

    /// <summary>The lower packet header bits, which store the sample count minus one.</summary>
    private const int CountMask = RepeatFlag - 1;

    /// <summary>The sample converter for this raster.</summary>
    private readonly TgaSamples _samples;

    /// <summary>The number of bytes occupied by one image sample.</summary>
    private readonly int _pixelBytes;

    /// <summary>The encoded raster bytes not yet consumed.</summary>
    private ReadOnlySpan<byte> _source;

    /// <summary>The number of output pixels not yet written.</summary>
    private int _pixelsLeft;

    /// <summary>The number of output pixels remaining in the current packet.</summary>
    private int _packetLeft;

    /// <summary>Whether the current packet repeats a sample.</summary>
    private bool _repeating;

    /// <summary>The decoded colour for the current run.</summary>
    private uint _color;

    /// <summary>Initializes a new instance of the <see cref="TgaPackets"/> struct.</summary>
    /// <param name="source">The bytes available to the raster, excluding known metadata.</param>
    /// <param name="samples">The converter for the file's image samples.</param>
    /// <param name="header">The raster layout.</param>
    internal TgaPackets(ReadOnlySpan<byte> source, TgaSamples samples, in TgaHeader header)
    {
        _source = source;
        _samples = samples;
        _pixelBytes = header.PixelBytes;
        _pixelsLeft = header.Size.Width * header.Size.Height;
        _packetLeft = header.Compressed ? 0 : _pixelsLeft;
    }

    /// <summary>Writes one scanline, reading another packet whenever the current packet ends.</summary>
    /// <param name="row">The output scanline in left-to-right order.</param>
    /// <param name="rightToLeft">Whether samples in the file start at the right edge.</param>
    internal void WriteRow(Span<uint> row, bool rightToLeft)
    {
        while (!row.IsEmpty)
        {
            if (_packetLeft == 0)
            {
                ReadPacket();
            }

            var count = Math.Min(_packetLeft, row.Length);
            var start = rightToLeft ? row.Length - count : 0;
            WritePacketPart(row.Slice(start, count), rightToLeft);
            _packetLeft -= count;
            _pixelsLeft -= count;
            row = rightToLeft ? row[..start] : row[count..];
        }
    }

    /// <summary>Reads a packet header and caches a repeated sample if present.</summary>
    /// <exception cref="InvalidDataException">The packet would overrun the raster.</exception>
    private void ReadPacket()
    {
        var code = Take(1)[0];
        _packetLeft = (code & CountMask) + 1;
        if (_packetLeft > _pixelsLeft)
        {
            throw new InvalidDataException("TGA packet runs past the end of the raster.");
        }

        _repeating = (code & RepeatFlag) != 0;
        if (_repeating)
        {
            _color = _samples.Read(Take(_pixelBytes));
        }
    }

    /// <summary>Writes the part of a packet that fits in the current scanline.</summary>
    /// <param name="output">The destination pixels for this part.</param>
    /// <param name="rightToLeft">Whether the first sample goes at the right edge.</param>
    private void WritePacketPart(Span<uint> output, bool rightToLeft)
    {
        if (_repeating)
        {
            output.Fill(_color);
            return;
        }

        var source = Take(output.Length * _pixelBytes);
        var column = rightToLeft ? output.Length - 1 : 0;
        var step = rightToLeft ? -1 : 1;
        var sourceOffset = 0;
        if (!rightToLeft && _samples.CanShuffle)
        {
            column = TgaBlueGreenRed.Write(source, output, _pixelBytes, _samples.HasStraightAlpha);
            sourceOffset = column * _pixelBytes;
        }

        for (var offset = sourceOffset; offset < source.Length; offset += _pixelBytes)
        {
            output[column] = _samples.Read(source[offset..]);
            column += step;
        }
    }

    /// <summary>Consumes a complete byte range or rejects truncated raster data.</summary>
    /// <param name="count">The bytes needed by the packet.</param>
    /// <returns>The bytes consumed.</returns>
    /// <exception cref="InvalidDataException">The remaining image data is too short.</exception>
    private ReadOnlySpan<byte> Take(int count)
    {
        if (count > _source.Length)
        {
            throw new InvalidDataException("Truncated TGA image data.");
        }

        var bytes = _source[..count];
        _source = _source[count..];
        return bytes;
    }
}
