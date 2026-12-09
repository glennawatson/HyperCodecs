// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.InteropServices;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Fits;

namespace HyperCodecs.Tests;

/// <summary>Checks lossless GZIP_1 and GZIP_2 images in FITS binary tables.</summary>
public sealed class FitsTiledImagesTests
{
    /// <summary>The width of the independently assembled FITS cube.</summary>
    private const int Width = 19;

    /// <summary>The height of the independently assembled FITS cube.</summary>
    private const int Height = 3;

    /// <summary>The number of planes in the independently assembled FITS cube.</summary>
    private const int Planes = 3;

    /// <summary>The number of samples in one plane.</summary>
    private const int PlaneValues = Width * Height;

    /// <summary>The start of the binary table after the primary and extension header blocks.</summary>
    private const int TableStart = FitsFraming.BlockBytes + FitsFraming.BlockBytes;

    /// <summary>Checks the edge tiles, nonzero heap start, interleaved unrelated column and higher-axis selection of an independent fixture.</summary>
    /// <param name="largeDescriptors">Whether descriptors use Q offsets rather than P.</param>
    /// <param name="shuffled">Whether gzip data has significance planes.</param>
    /// <param name="token">Cancels reading.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, true)]
    public async Task Read_RectangularTilesAndHigherAxes(bool largeDescriptors, bool shuffled, CancellationToken token)
    {
        var file = CreateCube(largeDescriptors, shuffled);
        var all = new short[PlaneValues];
        var physical = new double[PlaneValues];
        var redGreenBlueAlpha = new byte[PlaneValues * ImageSize.PixelBytes];
        var information = FitsImages.GetInformation(file, token);
        await Assert.That(information.HeaderDataUnitIndex).IsEqualTo(1);
        await Assert.That(information.PlaneCount).IsEqualTo(Planes);
        for (var plane = 0; plane < Planes; plane++)
        {
            var selection = new FitsImageSelection(1, plane);
            _ = FitsImages.ReadRaw(file, all, selection, token);
            _ = FitsImages.ReadPhysical(file, physical, selection, token);
            _ = FitsImages.Decode(file, redGreenBlueAlpha, selection, token);
            await Assert.That(all.AsSpan().SequenceEqual(Enumerable.Range(plane * PlaneValues, PlaneValues).Select(static value => (short)value).ToArray())).IsTrue();
            await Assert.That(physical[0]).IsEqualTo((double)(plane * PlaneValues));
            await Assert.That(redGreenBlueAlpha[0]).IsEqualTo((byte)0);
            await Assert.That(redGreenBlueAlpha[^ImageSize.PixelBytes]).IsEqualTo(byte.MaxValue);
        }
    }

    /// <summary>Checks that a damaged tile outside the requested group is not inflated or read.</summary>
    /// <param name="token">Cancels reading.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task Read_OnlyTouchesRequestedTiles(CancellationToken token)
    {
        var file = CreateCube(large: true, shuffled: false);
        BinaryPrimitives.WriteInt64BigEndian(file.AsSpan(TableStart + sizeof(int) + sizeof(long)), long.MaxValue);
        var values = new short[PlaneValues];
        var information = FitsImages.ReadRaw(file, values, new(1, Planes - 1), token);
        await Assert.That(information.PlaneCount).IsEqualTo(Planes);
        await Assert.That((int)values[0]).IsEqualTo((Planes - 1) * PlaneValues);
        await Assert.That(() => FitsImages.ReadRaw(file, values, token)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that the writer preserves the exact storage bits for all sample types.</summary>
    /// <param name="compression">The gzip tile mode to write.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(FitsTileCompression.Gzip)]
    [Arguments(FitsTileCompression.ShuffledGzip)]
    public async Task Encode_PreservesAllSampleTypes(FitsTileCompression compression, CancellationToken token)
    {
        var samples = Enumerable.Range(0, Width).Select(static value => (value * 0x31B2) ^ 0x6A7C3D).ToArray();
        await Assert.That(RoundTrip(samples.Select(static sample => (byte)sample).ToArray(), compression, token)).IsTrue();
        await Assert.That(RoundTrip(samples.Select(static sample => (short)sample).ToArray(), compression, token)).IsTrue();
        await Assert.That(RoundTrip(samples, compression, token)).IsTrue();
        await Assert.That(RoundTrip(samples.Select(static sample => ((long)sample << 0x20) | (uint)~sample).ToArray(), compression, token)).IsTrue();
        await Assert.That(RoundTrip(samples.Select(static sample => BitConverter.Int32BitsToSingle(sample | 0x7FC00000)).ToArray(), compression, token)).IsTrue();
        await Assert.That(RoundTrip(samples.Select(static sample => BitConverter.Int64BitsToDouble((uint)sample | 0x7FF8000000000000)).ToArray(), compression, token)).IsTrue();
    }

    /// <summary>Fuzzes byte widths around the vector and scalar boundary using arbitrary image contents.</summary>
    /// <param name="token">Cancels processing.</param>
    [Test]
    public void Encode_ShuffledRowsRoundTripRandomBits(CancellationToken token)
    {
        const int MaximumSamples = 65;
        const int Cases = 128;
        var samples = Gen.Int[1, MaximumSamples].SelectMany(static count => Gen.Long.Array[count]);
        samples.Sample(values => RoundTrip(values, FitsTileCompression.ShuffledGzip, token), iter: Cases, threads: 1);
    }

    /// <summary>Checks shortened final tiles remain within their own image plane.</summary>
    /// <param name="compression">The lossless tile codec.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(FitsTileCompression.ShuffledGzip)]
    [Arguments(FitsTileCompression.Rice)]
    public async Task Encode_RowGroupsDoNotCrossPlanes(FitsTileCompression compression, CancellationToken token)
    {
        const int RowWidth = 257;
        const int RowCount = 65;
        const int PlaneCount = 2;
        const int ValuesPerPlane = RowWidth * RowCount;
        const int TableRows = 4;
        var samples = Enumerable.Range(0, PlaneCount * ValuesPerPlane).Select(static index => (short)index).ToArray();
        var file = new ArrayBufferWriter<byte>();
        FitsImages.EncodeTiledSamples(samples, [RowWidth, RowCount, PlaneCount], FitsScaling.Identity, compression, file, token);
        var tableCount = file.WrittenSpan.IndexOf("NAXIS2  = "u8);
        var count = FitsHeaderCards.Integer(file.WrittenSpan.Slice(tableCount, FitsFraming.CardBytes));
        var plane = new short[ValuesPerPlane];
        _ = FitsImages.ReadRaw(file.WrittenSpan, plane, new(1, 1), token);
        await Assert.That(count).IsEqualTo((long)TableRows);
        await Assert.That(plane.AsSpan().SequenceEqual(samples.AsSpan(ValuesPerPlane))).IsTrue();
    }

    /// <summary>Checks a native packed row without canonicalizing NaNs or integer signs.</summary>
    /// <typeparam name="T">The managed sample type.</typeparam>
    /// <param name="values">The original row.</param>
    /// <param name="compression">The gzip variant.</param>
    /// <param name="token">Cancels processing.</param>
    /// <returns>Whether the original stored bits are preserved.</returns>
    private static bool RoundTrip<T>(ReadOnlySpan<T> values, FitsTileCompression compression, CancellationToken token)
        where T : unmanaged
    {
        var file = new ArrayBufferWriter<byte>();
        FitsImages.EncodeTiledSamples(values, [values.Length], FitsScaling.Identity, compression, file, token);
        var destination = new T[values.Length];
        var information = FitsImages.ReadRaw(file.WrittenSpan, destination, token);
        return information.Size == new ImageSize(values.Length, 1)
            && MemoryMarshal.AsBytes(values).SequenceEqual(MemoryMarshal.AsBytes(destination.AsSpan()));
    }

    /// <summary>Builds the fixture from explicit FITS cards, big-endian descriptors, and BCL gzip payloads, independent of the codec writer.</summary>
    /// <param name="large">Whether descriptors use Q.</param>
    /// <param name="shuffled">Whether the heap stores significance planes.</param>
    /// <returns>The complete synthetic file.</returns>
    private static byte[] CreateCube(bool large, bool shuffled)
    {
        const int CubeRows = 8;
        const int Gap = 7;
        var rowBytes = sizeof(int) + (large ? sizeof(long) + sizeof(long) : sizeof(int) + sizeof(int));
        var tableBytes = rowBytes * CubeRows;
        using var heap = new MemoryStream();
        var rows = new byte[tableBytes];
        WriteCubeTiles(rows, heap, rowBytes, large, shuffled);
        var file = new byte[TableStart + (int)FitsFraming.Padded(tableBytes + Gap + (int)heap.Length)];
        file.AsSpan(0, TableStart).Fill(FitsFraming.Space);
        var header = file.AsSpan(0, FitsFraming.BlockBytes);
        Card(ref header, "SIMPLE  =                    T"u8);
        Card(ref header, "BITPIX  =                    8"u8);
        Card(ref header, "NAXIS   =                    0"u8);
        Card(ref header, "EXTEND  =                    T"u8);
        Card(ref header, "END"u8);
        WriteCubeHeader(file.AsSpan(FitsFraming.BlockBytes, FitsFraming.BlockBytes), rowBytes, Gap + (int)heap.Length, tableBytes + Gap, large, shuffled);
        rows.CopyTo(file.AsSpan(TableStart));
        _ = heap.TryGetBuffer(out var compressed);
        compressed.AsSpan().CopyTo(file.AsSpan(TableStart + tableBytes + Gap));
        return file;
    }

    /// <summary>Writes the independent BINTABLE keywords in a deliberately noncanonical optional-card order.</summary>
    /// <param name="header">The padded extension header.</param>
    /// <param name="rowBytes">The physical bytes per row.</param>
    /// <param name="additional">The heap and gap byte count.</param>
    /// <param name="heapOffset">The offset from the start of table data.</param>
    /// <param name="large">Whether descriptors use Q offsets.</param>
    /// <param name="shuffled">Whether the tile bytes are shuffled.</param>
    private static void WriteCubeHeader(Span<byte> header, int rowBytes, int additional, int heapOffset, bool large, bool shuffled)
    {
        Card(ref header, "XTENSION= 'BINTABLE'"u8);
        Card(ref header, "BITPIX  =                    8"u8);
        Card(ref header, "NAXIS   =                    2"u8);
        Number(ref header, "NAXIS1  = "u8, rowBytes);
        Card(ref header, "NAXIS2  =                    8"u8);
        Number(ref header, "PCOUNT  = "u8, additional);
        Card(ref header, "GCOUNT  =                    1"u8);
        Card(ref header, "TFIELDS =                    2"u8);
        Number(ref header, "THEAP   = "u8, heapOffset);
        Card(ref header, "TTYPE2  = 'compressed_data '"u8);
        Card(ref header, large ? "TFORM2  = '1QB(1000)'"u8 : "TFORM2  = '1PB(1000)'"u8);
        Card(ref header, "TFORM1  = 'J'"u8);
        Card(ref header, "ZIMAGE  =                    T"u8);
        Card(ref header, shuffled ? "ZCMPTYPE= 'GZIP_2'"u8 : "ZCMPTYPE= 'GZIP_1'"u8);
        Card(ref header, "ZNAXIS3 =                    3"u8);
        Card(ref header, "ZNAXIS  =                    3"u8);
        Card(ref header, "ZBITPIX =                   16"u8);
        Card(ref header, "ZNAXIS2 =                    3"u8);
        Card(ref header, "ZNAXIS1 =                   19"u8);
        Card(ref header, "ZTILE1  =                   17"u8);
        Card(ref header, "ZTILE2  =                    2"u8);
        Card(ref header, "ZTILE3  =                    2"u8);
        Card(ref header, "END"u8);
    }

    /// <summary>Writes the rectangular cube tile rows in FITS axis order.</summary>
    /// <param name="rows">The descriptor table.</param>
    /// <param name="heap">The compressed heap.</param>
    /// <param name="rowBytes">The descriptor row stride.</param>
    /// <param name="large">Whether to use Q descriptors.</param>
    /// <param name="shuffled">Whether the samples should be shuffled.</param>
    private static void WriteCubeTiles(Span<byte> rows, MemoryStream heap, int rowBytes, bool large, bool shuffled)
    {
        const int TileWidth = 17;
        const int TileHeight = 2;
        for (var z = 0; z < Planes; z += TileHeight)
        {
            for (var y = 0; y < Height; y += TileHeight)
            {
                for (var x = 0; x < Width; x += TileWidth)
                {
                    var tile = CreateTile(x, y, z, shuffled);
                    var start = heap.Position;
                    using (var gzip = new GZipStream(heap, CompressionLevel.Fastest, leaveOpen: true))
                    {
                        gzip.Write(tile);
                    }

                    WriteDescriptor(rows[sizeof(int)..], start, heap.Position - start, large);
                    rows = rows[rowBytes..];
                }
            }
        }
    }

    /// <summary>Constructs the uncompressed pixels of one clipped tile from distinct sample coordinates.</summary>
    /// <param name="x">The first column.</param>
    /// <param name="y">The first row.</param>
    /// <param name="z">The first plane.</param>
    /// <param name="shuffled">Whether to group sample bytes by significance.</param>
    /// <returns>The exact byte order expected by the gzip member.</returns>
    private static byte[] CreateTile(int x, int y, int z, bool shuffled)
    {
        var width = Math.Min(0x11, Width - x);
        var height = Math.Min(sizeof(ushort), Height - y);
        var depth = Math.Min(sizeof(ushort), Planes - z);
        var count = width * height * depth;
        var tile = new byte[count * sizeof(short)];
        for (var index = 0; index < count; index++)
        {
            var value = (short)(((z + (index / (width * height))) * PlaneValues) + ((y + ((index / width) % height)) * Width) + x + (index % width));
            if (shuffled)
            {
                tile[index] = (byte)(value >> 0x8);
                tile[count + index] = (byte)value;
            }
            else
            {
                BinaryPrimitives.WriteInt16BigEndian(tile.AsSpan(index * sizeof(short)), value);
            }
        }

        return tile;
    }

    /// <summary>Writes a big-endian variable-size table descriptor.</summary>
    /// <param name="row">The first descriptor byte.</param>
    /// <param name="offset">The offset into the heap.</param>
    /// <param name="length">The gzip member length.</param>
    /// <param name="large">Whether to write Q fields.</param>
    private static void WriteDescriptor(Span<byte> row, long offset, long length, bool large)
    {
        if (large)
        {
            BinaryPrimitives.WriteInt64BigEndian(row, length);
            BinaryPrimitives.WriteInt64BigEndian(row[sizeof(long)..], offset);
        }
        else
        {
            BinaryPrimitives.WriteInt32BigEndian(row, (int)length);
            BinaryPrimitives.WriteInt32BigEndian(row[sizeof(int)..], (int)offset);
        }
    }

    /// <summary>Appends one FITS card to a space-filled logical block.</summary>
    /// <param name="header">The next writable FITS card.</param>
    /// <param name="value">The byte literal for the card.</param>
    private static void Card(ref Span<byte> header, scoped ReadOnlySpan<byte> value)
    {
        value.CopyTo(header);
        header = header[FitsFraming.CardBytes..];
    }

    /// <summary>Writes a card for one size derived from the fixture.</summary>
    /// <param name="header">The unwritten part of the header block.</param>
    /// <param name="name">The complete keyword and value indicator.</param>
    /// <param name="value">The value to format as ASCII.</param>
    private static void Number(ref Span<byte> header, scoped ReadOnlySpan<byte> name, int value)
    {
        Span<byte> number = stackalloc byte[FitsFraming.ValueEnd - FitsFraming.ValueStart];
        name.CopyTo(header);
        _ = System.Buffers.Text.Utf8Formatter.TryFormat(value, number, out var count);
        number[..count].CopyTo(header[(FitsFraming.ValueEnd - count)..]);
        header = header[FitsFraming.CardBytes..];
    }
}
