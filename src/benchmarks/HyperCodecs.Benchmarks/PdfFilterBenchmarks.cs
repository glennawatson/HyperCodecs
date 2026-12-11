// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Compression;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures the PDF text and run filters, PackBits and sample unpacking on 1 MB of image-like bytes.</summary>
public class PdfFilterBenchmarks
{
    /// <summary>The bytes encoded.</summary>
    private const int DataBytes = 1 << 20;

    /// <summary>The bytes in one PackBits row.</summary>
    private const int RowBytes = 4096;

    /// <summary>The bits of a wide sample.</summary>
    private const int WideBits = 16;

    /// <summary>The bits of a byte sample.</summary>
    private const int ByteBits = 8;

    /// <summary>The cap for prefix decoding, one byte past half the output.</summary>
    private const int PrefixBytes = (DataBytes / 2) + 1;

    /// <summary>The samples in one colour-keyed row.</summary>
    private const int KeyedSamples = DataBytes / sizeof(ushort);

    /// <summary>The last keyed value at each sample depth.</summary>
    private const int WideKeyEnd = ushort.MaxValue / 2;

    /// <summary>The last keyed byte value.</summary>
    private const int ByteKeyEnd = byte.MaxValue / 2;

    /// <summary>The length of a run of equal bytes, as flat image areas give.</summary>
    private const int RunLength = 24;

    /// <summary>The 1 MB of bytes: runs of equal bytes between noise.</summary>
    private readonly byte[] _data = new byte[DataBytes];

    /// <summary>The reused destination for every operation.</summary>
    private readonly byte[] _output = new byte[DataBytes * 3];

    /// <summary>The table used when unpacking one component.</summary>
    private readonly byte[] _sampleTable = new byte[byte.MaxValue + 1];

    /// <summary>The ASCII85 text.</summary>
    private byte[] _ascii85 = [];

    /// <summary>The ASCIIHex text.</summary>
    private byte[] _hex = [];

    /// <summary>The RunLength runs.</summary>
    private byte[] _runs = [];

    /// <summary>The PackBits packets.</summary>
    private byte[] _packBits = [];

    /// <summary>Builds the data and its encodings outside the workloads.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const uint Seed = 0x2545F491;
        var state = Seed;
        for (var index = 0; index < _data.Length; index++)
        {
            state = XorShift32.Next(state);
            _data[index] = ((index / RunLength) & 1) == 0 ? (byte)(index / RunLength) : (byte)state;
        }

        var token = CancellationToken.None;
        _ascii85 = _output.AsSpan(0, PdfAscii85.Encode(_data, _output, token)).ToArray();
        _hex = _output.AsSpan(0, PdfAsciiHex.Encode(_data, _output, token)).ToArray();
        _runs = _output.AsSpan(0, PdfRunLength.Encode(_data, _output, token)).ToArray();
        _packBits = _output.AsSpan(0, PackBits.Encode(_data, RowBytes, _output, token)).ToArray();
        for (var index = 0; index < _sampleTable.Length; index++)
        {
            _sampleTable[index] = (byte)(byte.MaxValue - index);
        }
    }

    /// <summary>Encodes the data as ASCII85.</summary>
    /// <returns>The bytes written.</returns>
    [Benchmark]
    public int Ascii85Encode() => PdfAscii85.Encode(_data, _output, CancellationToken.None);

    /// <summary>Decodes the ASCII85 text.</summary>
    /// <returns>The bytes written.</returns>
    [Benchmark]
    public int Ascii85Decode() => PdfAscii85.Decode(_ascii85, _output, CancellationToken.None).Written;

    /// <summary>Decodes the ASCII85 prefix that fits a capped destination.</summary>
    /// <returns>The bytes written.</returns>
    [Benchmark]
    public int Ascii85DecodePrefix() => PdfAscii85.DecodePrefix(_ascii85, _output.AsSpan(0, PrefixBytes), out _, CancellationToken.None).Written;

    /// <summary>Encodes the data as ASCIIHex.</summary>
    /// <returns>The bytes written.</returns>
    [Benchmark]
    public int AsciiHexEncode() => PdfAsciiHex.Encode(_data, _output, CancellationToken.None);

    /// <summary>Decodes the ASCIIHex text.</summary>
    /// <returns>The bytes written.</returns>
    [Benchmark]
    public int AsciiHexDecode() => PdfAsciiHex.Decode(_hex, _output, CancellationToken.None).Written;

    /// <summary>Decodes the ASCIIHex prefix that fits a capped destination.</summary>
    /// <returns>The bytes written.</returns>
    [Benchmark]
    public int AsciiHexDecodePrefix() => PdfAsciiHex.DecodePrefix(_hex, _output.AsSpan(0, PrefixBytes), out _, CancellationToken.None).Written;

    /// <summary>Encodes the data as RunLength runs.</summary>
    /// <returns>The bytes written.</returns>
    [Benchmark]
    public int RunLengthEncode() => PdfRunLength.Encode(_data, _output, CancellationToken.None);

    /// <summary>Decodes the RunLength runs.</summary>
    /// <returns>The bytes written.</returns>
    [Benchmark]
    public int RunLengthDecode() => PdfRunLength.Decode(_runs, _output, CancellationToken.None);

    /// <summary>Decodes the RunLength prefix that fits a capped destination.</summary>
    /// <returns>The bytes written.</returns>
    [Benchmark]
    public int RunLengthDecodePrefix() => PdfRunLength.DecodePrefix(_runs, _output.AsSpan(0, PrefixBytes), out _, CancellationToken.None);

    /// <summary>Encodes the data as PackBits rows.</summary>
    /// <returns>The bytes written.</returns>
    [Benchmark]
    public int PackBitsEncode() => PackBits.Encode(_data, RowBytes, _output, CancellationToken.None);

    /// <summary>Decodes the PackBits rows.</summary>
    [Benchmark]
    public void PackBitsDecode() => PackBits.Decode(_packBits, _output.AsSpan(0, DataBytes), DataBytes / RowBytes, CancellationToken.None);

    /// <summary>Unpacks the data as 1-bit samples, eight per byte.</summary>
    [Benchmark]
    public void UnpackOneBit() => PackedSamples.Unpack(_data, 1, _output.AsSpan(0, DataBytes + DataBytes));

    /// <summary>Unpacks the data as 16-bit samples, rounding each to 8 bits.</summary>
    [Benchmark]
    public void UnpackSixteenBit() => PackedSamples.Unpack(_data, WideBits, _output.AsSpan(0, DataBytes / sizeof(ushort)));

    /// <summary>Unpacks 16-bit samples and builds an alpha mask from their raw values.</summary>
    [Benchmark]
    public void UnpackKeyedSixteenBit() =>
        PackedSamples.Unpack(_data, WideBits, _sampleTable, [0, WideKeyEnd], _output.AsSpan(0, KeyedSamples), _output.AsSpan(KeyedSamples, KeyedSamples));

    /// <summary>Unpacks byte samples and builds an alpha mask.</summary>
    [Benchmark]
    public void UnpackKeyedEightBit() =>
        PackedSamples.Unpack(_data, ByteBits, _sampleTable, [0, ByteKeyEnd], _output.AsSpan(0, KeyedSamples), _output.AsSpan(KeyedSamples, KeyedSamples));

    /// <summary>Unpacks single-bit samples and builds an alpha mask.</summary>
    [Benchmark]
    public void UnpackKeyedOneBit() =>
        PackedSamples.Unpack(_data, 1, _sampleTable, [0, 0], _output.AsSpan(0, KeyedSamples), _output.AsSpan(KeyedSamples, KeyedSamples));
}
