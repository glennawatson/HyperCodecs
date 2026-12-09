// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Benchmarks;

/// <summary>Reads packed TIFF raster bytes directly from a strip, with either TIFF fill order.</summary>
public class TiffBilevelDecodeBenchmarks
{
    /// <summary>The odd image width exercises padding as well as complete bytes.</summary>
    private const uint Columns = 2_049;

    /// <summary>The page's row count.</summary>
    private const uint Rows = 1_024;

    /// <summary>The size of a baseline directory used here.</summary>
    private const ushort Entries = 9;

    /// <summary>The file-relative directory location.</summary>
    private const int DirectoryOffset = sizeof(ulong);

    /// <summary>The first sample byte after the directory.</summary>
    private const int RasterOffset = DirectoryOffset + sizeof(ushort) + (Entries * ClassicTiffFields.EntryBytes) + sizeof(uint);

    /// <summary>The reusable packed output buffer.</summary>
    private readonly byte[] _packed = new byte[new ImageSize((int)Columns, (int)Rows).BilevelByteCount];

    /// <summary>The complete uncompressed TIFF.</summary>
    private byte[] _source = [];

    /// <summary>Gets or sets whether the TIFF stores the first pixel in the least significant bit.</summary>
    [Params(false, true)]
    public bool LeastSignificantBitFirst { get; set; }

    /// <summary>Creates a one-strip WhiteIsZero TIFF outside the measured method.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const uint Signature = 0x002A4949;
        const int FillOrderLeastSignificantBit = 2;
        const byte Pattern = 0x96;
        _source = new byte[RasterOffset + _packed.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(_source, Signature);
        BinaryPrimitives.WriteUInt32LittleEndian(_source.AsSpan(sizeof(uint)), DirectoryOffset);
        BinaryPrimitives.WriteUInt16LittleEndian(_source.AsSpan(DirectoryOffset), Entries);
        var entries = _source.AsSpan(DirectoryOffset + sizeof(ushort));
        entries = ClassicTiffFields.WriteEntry(entries, TiffTag.Width, TiffFieldType.Long, 1, Columns);
        entries = ClassicTiffFields.WriteEntry(entries, TiffTag.Height, TiffFieldType.Long, 1, Rows);
        entries = ClassicTiffFields.WriteEntry(entries, TiffTag.BitsPerSample, TiffFieldType.Short, 1, 1);
        entries = ClassicTiffFields.WriteEntry(entries, TiffTag.Compression, TiffFieldType.Short, 1, TiffCompression.Uncompressed);
        entries = ClassicTiffFields.WriteEntry(entries, TiffTag.Photometric, TiffFieldType.Short, 1, 0);
        entries = ClassicTiffFields.WriteEntry(entries, TiffTag.FillOrder, TiffFieldType.Short, 1, LeastSignificantBitFirst ? FillOrderLeastSignificantBit : 1U);
        entries = ClassicTiffFields.WriteEntry(entries, TiffTag.StripOffsets, TiffFieldType.Long, 1, RasterOffset);
        entries = ClassicTiffFields.WriteEntry(entries, TiffTag.RowsPerStrip, TiffFieldType.Long, 1, Rows);
        _ = ClassicTiffFields.WriteEntry(entries, TiffTag.StripByteCounts, TiffFieldType.Long, 1, (uint)_packed.Length);
        _source.AsSpan(RasterOffset).Fill(Pattern);
    }

    /// <summary>Normalizes the source bit order and polarity into an existing buffer.</summary>
    /// <returns>The first packed output byte.</returns>
    [Benchmark]
    public byte DecodeBilevel()
    {
        _ = TiffImages.DecodeBilevel(_source, 0, _packed, CancellationToken.None);
        return _packed[0];
    }
}
