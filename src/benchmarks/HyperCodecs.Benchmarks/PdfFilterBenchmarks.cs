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

    /// <summary>The length of a run of equal bytes, as flat image areas give.</summary>
    private const int RunLength = 24;

    /// <summary>The 1 MB of bytes: runs of equal bytes between noise.</summary>
    private readonly byte[] _data = new byte[DataBytes];

    /// <summary>The reused destination for every operation.</summary>
    private readonly byte[] _output = new byte[DataBytes * 3];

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
        const int FirstShift = 13;
        const int SecondShift = 17;
        const int ThirdShift = 5;
        var state = Seed;
        for (var index = 0; index < _data.Length; index++)
        {
            state ^= state << FirstShift;
            state ^= state >> SecondShift;
            state ^= state << ThirdShift;
            _data[index] = ((index / RunLength) & 1) == 0 ? (byte)(index / RunLength) : (byte)state;
        }

        var token = CancellationToken.None;
        _ascii85 = _output.AsSpan(0, PdfAscii85.Encode(_data, _output, token)).ToArray();
        _hex = _output.AsSpan(0, PdfAsciiHex.Encode(_data, _output, token)).ToArray();
        _runs = _output.AsSpan(0, PdfRunLength.Encode(_data, _output, token)).ToArray();
        _packBits = _output.AsSpan(0, PackBits.Encode(_data, RowBytes, _output, token)).ToArray();
    }

    /// <summary>Encodes the data as ASCII85.</summary>
    /// <returns>The bytes written.</returns>
    [Benchmark]
    public int Ascii85Encode() => PdfAscii85.Encode(_data, _output, CancellationToken.None);

    /// <summary>Decodes the ASCII85 text.</summary>
    /// <returns>The bytes written.</returns>
    [Benchmark]
    public int Ascii85Decode() => PdfAscii85.Decode(_ascii85, _output, CancellationToken.None).Written;

    /// <summary>Encodes the data as ASCIIHex.</summary>
    /// <returns>The bytes written.</returns>
    [Benchmark]
    public int AsciiHexEncode() => PdfAsciiHex.Encode(_data, _output, CancellationToken.None);

    /// <summary>Decodes the ASCIIHex text.</summary>
    /// <returns>The bytes written.</returns>
    [Benchmark]
    public int AsciiHexDecode() => PdfAsciiHex.Decode(_hex, _output, CancellationToken.None).Written;

    /// <summary>Encodes the data as RunLength runs.</summary>
    /// <returns>The bytes written.</returns>
    [Benchmark]
    public int RunLengthEncode() => PdfRunLength.Encode(_data, _output, CancellationToken.None);

    /// <summary>Decodes the RunLength runs.</summary>
    /// <returns>The bytes written.</returns>
    [Benchmark]
    public int RunLengthDecode() => PdfRunLength.Decode(_runs, _output, CancellationToken.None);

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
}
