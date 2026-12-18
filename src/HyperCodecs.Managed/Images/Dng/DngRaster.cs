// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Dng;

/// <summary>Maps the strip or tile table to checked regions in an image.</summary>
internal readonly ref struct DngRaster
{
    /// <summary>The TIFF planar configuration for separate planes.</summary>
    private const ulong SeparatePlanes = 2;

    /// <summary>The checked strip or tile offsets.</summary>
    private readonly DngField _offsets;

    /// <summary>The checked strip or tile lengths.</summary>
    private readonly DngField _lengths;

    /// <summary>The stored image size.</summary>
    private readonly ImageSize _size;

    /// <summary>The full segment width and height.</summary>
    private readonly ImageSize _segmentSize;

    /// <summary>The number of segment columns.</summary>
    private readonly int _columns;

    /// <summary>The number of strips or tiles in one plane group.</summary>
    private readonly int _segmentsPerPlane;

    /// <summary>Whether the segments are tiles.</summary>
    private readonly bool _tiled;

    /// <summary>Initializes a new instance of the <see cref="DngRaster"/> struct.</summary>
    /// <param name="directory">The directory holding the segment offset and byte count tables.</param>
    /// <param name="size">The stored image dimensions in pixels.</param>
    /// <param name="samplesPerPixel">The number of image planes when samples are stored separately.</param>
    /// <exception cref="InvalidDataException">The segment tables do not match the stored image geometry.</exception>
    internal DngRaster(DngDirectory directory, ImageSize size, int samplesPerPixel)
    {
        _size = size;
        _tiled = directory.Find(DngTags.TileOffsets).Count != 0;
        _offsets = directory.Find(_tiled ? DngTags.TileOffsets : DngTags.StripOffsets);
        _lengths = directory.Find(_tiled ? DngTags.TileByteCounts : DngTags.StripByteCounts);
        _segmentSize = _tiled
            ? new(directory.ReadPositive(DngTags.TileWidth, 0), directory.ReadPositive(DngTags.TileHeight, 0))
            : new(size.Width, ReadRowsPerStrip(directory, size.Height));
        IsPlanar = ReadPlanar(directory);
        var planes = IsPlanar ? samplesPerPixel : 1;
        _columns = DivideUp(size.Width, _segmentSize.Width);
        var rows = DivideUp(size.Height, _segmentSize.Height);
        if (_columns > int.MaxValue / rows / planes || _offsets.Count != _columns * rows * planes || _lengths.Count != _offsets.Count)
        {
            throw new InvalidDataException("The Digital Negative segment tables do not match the image dimensions.");
        }

        _segmentsPerPlane = _columns * rows;
    }

    /// <summary>Gets the total number of strips or tiles, including separate planes.</summary>
    internal int Count => _offsets.Count;

    /// <summary>Gets whether each plane is stored separately.</summary>
    internal bool IsPlanar { get; }

    /// <summary>Gets the stored and visible dimensions of a segment.</summary>
    /// <param name="index">The zero-based index in the strip or tile table.</param>
    /// <returns>The segment's full bounds and its intersection with the stored image.</returns>
    internal DngSegment Segment(int index)
    {
        var local = index % _segmentsPerPlane;
        var x = (local % _columns) * _segmentSize.Width;
        var y = (local / _columns) * _segmentSize.Height;
        var width = Math.Min(_segmentSize.Width, _size.Width - x);
        var height = Math.Min(_segmentSize.Height, _size.Height - y);
        return new(x, y, width, height, _segmentSize.Width, _tiled ? _segmentSize.Height : height, index / _segmentsPerPlane);
    }

    /// <summary>Gets the checked encoded strip or tile bytes.</summary>
    /// <param name="source">The complete encoded file.</param>
    /// <param name="index">The zero-based index in the strip or tile table.</param>
    /// <returns>The encoded segment bytes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ReadOnlySpan<byte> Data(ReadOnlySpan<byte> source, int index) => source[DataRange(source.Length, index)];

    /// <summary>Gets the checked file-relative strip or tile range.</summary>
    /// <param name="sourceLength">The encoded file length in bytes.</param>
    /// <param name="index">The zero-based index in the strip or tile table.</param>
    /// <returns>The byte range relative to the TIFF header.</returns>
    /// <exception cref="InvalidDataException">The segment is empty or extends beyond the file.</exception>
    internal Range DataRange(int sourceLength, int index)
    {
        var length = _lengths.ReadUnsigned(index);
        var offset = _offsets.ReadUnsigned(index);
        if (length == 0 || offset > (uint)sourceLength || length > (uint)sourceLength - offset)
        {
            throw new InvalidDataException("A Digital Negative segment extends outside the encoded file.");
        }

        return (int)offset..(int)(offset + length);
    }

    /// <summary>Reads the strip height, limiting a single oversized strip to the image height.</summary>
    /// <param name="directory">The image directory.</param>
    /// <param name="height">The total stored rows.</param>
    /// <returns>The maximum number of rows in a strip.</returns>
    /// <exception cref="InvalidDataException">The file declares a strip height of zero.</exception>
    private static int ReadRowsPerStrip(DngDirectory directory, int height)
    {
        var rows = directory.ReadScalar(DngTags.RowsPerStrip, uint.MaxValue);
        return rows == 0 ? throw new InvalidDataException("The Digital Negative has a zero strip height.") : (int)Math.Min((uint)height, rows);
    }

    /// <summary>Determines whether samples are interleaved or stored in separate planes.</summary>
    /// <param name="directory">The image directory.</param>
    /// <returns>Whether each sample plane has its own sequence of strips or tiles.</returns>
    /// <exception cref="InvalidDataException">The planar configuration code is invalid.</exception>
    private static bool ReadPlanar(DngDirectory directory) => directory.ReadScalar(DngTags.PlanarConfiguration, 1) switch
    {
        1 => false,
        SeparatePlanes => true,
        _ => throw new InvalidDataException("Invalid Digital Negative planar configuration.")
    };

    /// <summary>Divides positive dimensions and rounds up without risking overflow.</summary>
    /// <param name="value">The size of the stored dimension.</param>
    /// <param name="divisor">The nominal segment size along that dimension.</param>
    /// <returns>The number of segments covering the dimension.</returns>
    private static int DivideUp(int value, int divisor) => ((value - 1) / divisor) + 1;
}
