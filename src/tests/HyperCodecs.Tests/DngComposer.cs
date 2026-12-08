// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Tests;

/// <summary>Writes classic TIFF files with arbitrary directories so that damaged Digital Negative layouts can be built.</summary>
internal sealed class DngComposer
{
    /// <summary>The TIFF byte field code.</summary>
    internal const ushort ByteType = 1;

    /// <summary>The TIFF ASCII field code.</summary>
    internal const ushort AsciiType = 2;

    /// <summary>The TIFF unsigned short field code.</summary>
    internal const ushort ShortType = 3;

    /// <summary>The TIFF unsigned long field code.</summary>
    internal const ushort LongType = 4;

    /// <summary>The tag for the image kind.</summary>
    internal const ushort NewSubfileType = 254;

    /// <summary>The tag for the stored column count.</summary>
    internal const ushort Width = 256;

    /// <summary>The tag for the stored row count.</summary>
    internal const ushort Height = 257;

    /// <summary>The tag for the precision of each sample.</summary>
    internal const ushort BitsPerSample = 258;

    /// <summary>The tag for the compression code.</summary>
    internal const ushort Compression = 259;

    /// <summary>The tag for the colour interpretation.</summary>
    internal const ushort Photometric = 262;

    /// <summary>The tag for the bit order inside bytes.</summary>
    internal const ushort FillOrder = 266;

    /// <summary>The tag for the strip locations.</summary>
    internal const ushort StripOffsets = 273;

    /// <summary>The tag for the image orientation.</summary>
    internal const ushort Orientation = 274;

    /// <summary>The tag for the number of samples per pixel.</summary>
    internal const ushort SamplesPerPixel = 277;

    /// <summary>The tag for the number of rows in a strip.</summary>
    internal const ushort RowsPerStrip = 278;

    /// <summary>The tag for the strip lengths.</summary>
    internal const ushort StripByteCounts = 279;

    /// <summary>The tag for the sample plane layout.</summary>
    internal const ushort PlanarConfiguration = 284;

    /// <summary>The tag for the child directory pointers.</summary>
    internal const ushort SubImageFileDirectories = 330;

    /// <summary>The tag for the sample format.</summary>
    internal const ushort SampleFormat = 339;

    /// <summary>The tag for the shared JPEG tables.</summary>
    internal const ushort JpegTables = 347;

    /// <summary>The tag for the tile width.</summary>
    internal const ushort TileWidth = 322;

    /// <summary>The tag for the tile height.</summary>
    internal const ushort TileHeight = 323;

    /// <summary>The tag for the tile locations.</summary>
    internal const ushort TileOffsets = 324;

    /// <summary>The tag for the tile lengths.</summary>
    internal const ushort TileByteCounts = 325;

    /// <summary>The tag for the colour filter repeat dimensions.</summary>
    internal const ushort ColorFilterArrayRepeat = 33_421;

    /// <summary>The tag for the colour filter indices.</summary>
    internal const ushort ColorFilterArrayPattern = 33_422;

    /// <summary>The tag for the DNG version.</summary>
    internal const ushort Version = 50_706;

    /// <summary>The tag for the DNG backward version.</summary>
    internal const ushort BackwardVersion = 50_707;

    /// <summary>The tag for the camera name.</summary>
    internal const ushort UniqueCameraModel = 50_708;

    /// <summary>The tag for the colour filter plane colours.</summary>
    internal const ushort ColorFilterArrayPlaneColor = 50_710;

    /// <summary>The tag for the active area.</summary>
    internal const ushort ActiveArea = 50_829;

    /// <summary>The tag for ordered blocks in a raw tile.</summary>
    internal const ushort SubTileBlockSize = 50_974;

    /// <summary>The tag for raw row interleaving.</summary>
    internal const ushort RowInterleaveFactor = 50_975;

    /// <summary>The size of the file header.</summary>
    private const int HeaderLength = 8;

    /// <summary>The size of one directory entry.</summary>
    private const int EntryLength = 12;

    /// <summary>The size of the entry count.</summary>
    private const int CountLength = 2;

    /// <summary>The size of the next directory pointer.</summary>
    private const int NextLength = 4;

    /// <summary>The classic TIFF magic number.</summary>
    private const ushort Magic = 42;

    /// <summary>The largest value stored inline in an entry.</summary>
    private const int InlineLength = 4;

    /// <summary>The offset of the field count in an entry.</summary>
    private const int CountOffset = 4;

    /// <summary>The offset of the value slot in an entry.</summary>
    private const int ValueOffset = 8;

    /// <summary>The directories and their fields.</summary>
    private readonly List<List<FieldSpec>> _directories = [];

    /// <summary>The next directory index of each directory, or negative when none.</summary>
    private readonly List<int> _next = [];

    /// <summary>The out-of-line data blocks that offset tables point at.</summary>
    private readonly List<byte[]> _blobs = [];

    /// <summary>Initializes a new instance of the <see cref="DngComposer"/> class.</summary>
    /// <param name="bigEndian">Whether integers are written big-endian.</param>
    internal DngComposer(bool bigEndian = false) => BigEndian = bigEndian;

    /// <summary>Gets a value indicating whether integers are written big-endian.</summary>
    internal bool BigEndian { get; }

    /// <summary>Adds an empty directory.</summary>
    /// <returns>The directory index.</returns>
    internal int AddDirectory()
    {
        _directories.Add([]);
        _next.Add(-1);
        return _directories.Count - 1;
    }

    /// <summary>Adds an out-of-line data block.</summary>
    /// <param name="data">The block bytes.</param>
    /// <returns>The block index.</returns>
    internal int AddBlob(byte[] data)
    {
        _blobs.Add(data);
        return _blobs.Count - 1;
    }

    /// <summary>Removes every field with a tag so that it can be replaced.</summary>
    /// <param name="directory">The directory index.</param>
    /// <param name="tag">The tag.</param>
    internal void Remove(int directory, ushort tag) => _directories[directory].RemoveAll(field => field.Tag == tag);

    /// <summary>Links a directory to the next one in the main chain.</summary>
    /// <param name="directory">The directory index.</param>
    /// <param name="next">The next directory index.</param>
    internal void SetNext(int directory, int next) => _next[directory] = next;

    /// <summary>Adds unsigned short values.</summary>
    /// <param name="directory">The directory index.</param>
    /// <param name="tag">The tag.</param>
    /// <param name="values">The values.</param>
    internal void Short(int directory, ushort tag, params ushort[] values)
    {
        var data = new byte[values.Length * sizeof(ushort)];
        for (var index = 0; index < values.Length; index++)
        {
            Write16(data.AsSpan(index * sizeof(ushort)), values[index]);
        }

        Raw(directory, tag, ShortType, (uint)values.Length, data);
    }

    /// <summary>Adds unsigned long values.</summary>
    /// <param name="directory">The directory index.</param>
    /// <param name="tag">The tag.</param>
    /// <param name="values">The values.</param>
    internal void Long(int directory, ushort tag, params uint[] values) => Raw(directory, tag, LongType, (uint)values.Length, EncodeLongs(values));

    /// <summary>Adds byte values.</summary>
    /// <param name="directory">The directory index.</param>
    /// <param name="tag">The tag.</param>
    /// <param name="values">The values.</param>
    internal void Bytes(int directory, ushort tag, params byte[] values) => Raw(directory, tag, ByteType, (uint)values.Length, values);

    /// <summary>Adds a field of any type.</summary>
    /// <param name="directory">The directory index.</param>
    /// <param name="tag">The tag.</param>
    /// <param name="type">The field type.</param>
    /// <param name="count">The declared element count.</param>
    /// <param name="data">The encoded value bytes.</param>
    internal void Raw(int directory, ushort tag, ushort type, uint count, byte[] data) =>
        _directories[directory].Add(new(tag, type, count, _ => data));

    /// <summary>Adds a long field holding the offsets of other directories.</summary>
    /// <param name="directory">The directory index.</param>
    /// <param name="tag">The tag.</param>
    /// <param name="targets">The directory indices to point at.</param>
    internal void Pointers(int directory, ushort tag, params int[] targets) =>
        _directories[directory].Add(new(tag, LongType, (uint)targets.Length, place => EncodeLongs([.. targets.Select(target => (uint)place.Directories[target])])));

    /// <summary>Adds an offset table and a byte count table for blocks.</summary>
    /// <param name="directory">The directory index.</param>
    /// <param name="offsetsTag">The offset table tag.</param>
    /// <param name="countsTag">The byte count table tag.</param>
    /// <param name="blobs">The block indices.</param>
    internal void Segments(int directory, ushort offsetsTag, ushort countsTag, params int[] blobs)
    {
        _directories[directory].Add(new(offsetsTag, LongType, (uint)blobs.Length, place => EncodeLongs([.. blobs.Select(blob => (uint)place.Blobs[blob])])));
        Long(directory, countsTag, [.. blobs.Select(blob => (uint)_blobs[blob].Length)]);
    }

    /// <summary>Writes the file.</summary>
    /// <returns>The encoded TIFF.</returns>
    internal byte[] Build()
    {
        var directoryOffsets = new int[_directories.Count];
        var cursor = HeaderLength;
        for (var index = 0; index < _directories.Count; index++)
        {
            directoryOffsets[index] = cursor;
            cursor += CountLength + (_directories[index].Count * EntryLength) + NextLength;
        }

        var provisional = new Placement(directoryOffsets, new int[_blobs.Count]);
        var dataStart = cursor;
        foreach (var field in _directories.SelectMany(static fields => fields))
        {
            var length = field.Value(provisional).Length;
            cursor += length > InlineLength ? (length + 1) & ~1 : 0;
        }

        var blobOffsets = new int[_blobs.Count];
        for (var index = 0; index < _blobs.Count; index++)
        {
            blobOffsets[index] = cursor;
            cursor += _blobs[index].Length;
        }

        var placement = new Placement(directoryOffsets, blobOffsets);
        var file = new byte[cursor];
        (BigEndian ? "MM"u8 : "II"u8).CopyTo(file);
        Write16(file.AsSpan(CountLength), Magic);
        Write32(file.AsSpan(CountOffset), (uint)(_directories.Count == 0 ? 0 : directoryOffsets[0]));
        var dataCursor = dataStart;
        for (var index = 0; index < _directories.Count; index++)
        {
            dataCursor = WriteDirectory(file, index, placement, dataCursor, directoryOffsets);
        }

        for (var index = 0; index < _blobs.Count; index++)
        {
            _blobs[index].CopyTo(file, blobOffsets[index]);
        }

        return file;
    }

    /// <summary>Writes one directory and its out-of-line values.</summary>
    /// <param name="file">The file being built.</param>
    /// <param name="index">The directory index.</param>
    /// <param name="placement">The final offsets.</param>
    /// <param name="dataCursor">The next free out-of-line offset.</param>
    /// <param name="directoryOffsets">The directory offsets.</param>
    /// <returns>The offset after the values this directory stored out of line.</returns>
    private int WriteDirectory(byte[] file, int index, Placement placement, int dataCursor, int[] directoryOffsets)
    {
        var fields = _directories[index].OrderBy(static field => field.Tag).ToArray();
        var offset = directoryOffsets[index];
        Write16(file.AsSpan(offset), (ushort)fields.Length);
        var entry = offset + CountLength;
        foreach (var field in fields)
        {
            var value = field.Value(placement);
            Write16(file.AsSpan(entry), field.Tag);
            Write16(file.AsSpan(entry + sizeof(ushort)), field.Type);
            Write32(file.AsSpan(entry + CountOffset), field.Count);
            if (value.Length > InlineLength)
            {
                Write32(file.AsSpan(entry + ValueOffset), (uint)dataCursor);
                value.CopyTo(file, dataCursor);
                dataCursor += (value.Length + 1) & ~1;
            }
            else
            {
                value.CopyTo(file, entry + ValueOffset);
            }

            entry += EntryLength;
        }

        var nextIndex = _next[index];
        Write32(file.AsSpan(entry), nextIndex < 0 ? 0 : (uint)directoryOffsets[nextIndex]);
        return dataCursor;
    }

    /// <summary>Encodes long values in file order.</summary>
    /// <param name="values">The values.</param>
    /// <returns>The encoded bytes.</returns>
    private byte[] EncodeLongs(uint[] values)
    {
        var data = new byte[values.Length * sizeof(uint)];
        for (var index = 0; index < values.Length; index++)
        {
            Write32(data.AsSpan(index * sizeof(uint)), values[index]);
        }

        return data;
    }

    /// <summary>Writes a two-byte number using the file byte order.</summary>
    /// <param name="destination">The output.</param>
    /// <param name="value">The value.</param>
    private void Write16(Span<byte> destination, ushort value)
    {
        if (BigEndian)
        {
            BinaryPrimitives.WriteUInt16BigEndian(destination, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt16LittleEndian(destination, value);
        }
    }

    /// <summary>Writes a 32-bit number in file order.</summary>
    /// <param name="destination">The output.</param>
    /// <param name="value">The value.</param>
    private void Write32(Span<byte> destination, uint value)
    {
        if (BigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(destination, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(destination, value);
        }
    }

    /// <summary>The file offsets of directories and blocks.</summary>
    /// <param name="Directories">The directory offsets.</param>
    /// <param name="Blobs">The block offsets.</param>
    private readonly record struct Placement(int[] Directories, int[] Blobs);

    /// <summary>One directory field whose value may depend on file offsets.</summary>
    /// <param name="Tag">The tag.</param>
    /// <param name="Type">The field type.</param>
    /// <param name="Count">The declared element count.</param>
    /// <param name="Value">Produces the encoded value bytes.</param>
    private readonly record struct FieldSpec(ushort Tag, ushort Type, uint Count, Func<Placement, byte[]> Value);
}
