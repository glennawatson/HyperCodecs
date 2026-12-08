// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Bmp;

namespace HyperCodecs.Benchmarks;

/// <summary>Decodes native BMP index rows without materializing an RGBA raster.</summary>
public class BmpIndexedDecodeBenchmarks
{
    /// <summary>The odd width crosses four maximum-length RLE packets.</summary>
    private const int Width = 1_025;

    /// <summary>The number of output rows.</summary>
    private const int Height = 257;

    /// <summary>The size of the two RGBTRIPLE entries in the core header palette.</summary>
    private const int MonochromePaletteBytes = 6;

    /// <summary>The monochrome row width, including DWORD alignment.</summary>
    private const int MonochromeStoredRow = ((Width + (sizeof(uint) * BmpHeader.IndexDepth) - 1) / (sizeof(uint) * BmpHeader.IndexDepth)) * sizeof(uint);

    /// <summary>The number of palette entries in the four-bit DIB.</summary>
    private const int RunLength4Colors = 1 << BmpHeader.NibbleDepth;

    /// <summary>The length of an RLE escape code and command byte.</summary>
    private const int RunLengthCommandBytes = sizeof(ushort);

    /// <summary>The bytes preceding the RLE4 payload.</summary>
    private const int RunLength4HeaderBytes = BmpHeader.InformationLength + (RunLength4Colors * sizeof(uint));

    /// <summary>The DIB with reversed black-and-white palette entries.</summary>
    private readonly byte[] _monochrome = new byte[BmpHeader.CoreLength + MonochromePaletteBytes + (MonochromeStoredRow * Height)];

    /// <summary>The RLE4 DIB containing word-aligned absolute commands.</summary>
    private readonly ArrayBufferWriter<byte> _runLength4 = new();

    /// <summary>The BMP containing RLE8 literal commands.</summary>
    private readonly ArrayBufferWriter<byte> _runLength8 = new();

    /// <summary>The output buffer reused by all cases.</summary>
    private readonly byte[] _output = new byte[Width * Height * PackedRedGreenBlueSamples.PixelBytes];

    /// <summary>Builds valid BMP inputs once outside the measured operations.</summary>
    [GlobalSetup]
    public void Setup()
    {
        SetupMonochrome();
        SetupRunLength4();
        SetupRunLength8();
    }

    /// <summary>Copies aligned monochrome scanlines, normalizing the reversed palette.</summary>
    /// <returns>The first packed output byte.</returns>
    [Benchmark]
    public byte DecodeWhiteIsOne()
    {
        BmpImages.OpenIndexedDib(_monochrome, CancellationToken.None).DecodeBilevel(_output, CancellationToken.None);
        return _output[0];
    }

    /// <summary>Reads an RLE4 image into packed native indices.</summary>
    /// <returns>The first packed output byte.</returns>
    [Benchmark]
    public byte DecodeRunLength4()
    {
        BmpImages.OpenIndexedDib(_runLength4.WrittenSpan, CancellationToken.None).Decode(_output, CancellationToken.None);
        return _output[0];
    }

    /// <summary>Reads an RLE8 image into byte-wide native indices.</summary>
    /// <returns>The first output index.</returns>
    [Benchmark]
    public byte DecodeRunLength8()
    {
        BmpImages.OpenIndexed(_runLength8.WrittenSpan, CancellationToken.None).Decode(_output, CancellationToken.None);
        return _output[0];
    }

    /// <summary>Writes packed bilevel rows using the display raster entry point.</summary>
    /// <returns>The first packed output byte.</returns>
    [Benchmark]
    public byte DecodeImportBilevel()
    {
        BmpImages.OpenRasterDib(_monochrome, CancellationToken.None).Decode(_output, CancellationToken.None);
        return _output[0];
    }

    /// <summary>Expands RLE4 packets directly to packed RGB24.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodeImportRunLength4()
    {
        BmpImages.OpenRasterDib(_runLength4.WrittenSpan, CancellationToken.None).Decode(_output, CancellationToken.None);
        return _output[0];
    }

    /// <summary>Expands RLE8 packets directly to packed RGB24.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodeImportRunLength8()
    {
        BmpImages.OpenRaster(_runLength8.WrittenSpan, CancellationToken.None).Decode(_output, CancellationToken.None);
        return _output[0];
    }

    /// <summary>Builds a core DIB with an opaque white first entry and alternating pixel bits.</summary>
    private void SetupMonochrome()
    {
        ReadOnlySpan<byte> prefix = [0x0C, 0, 0, 0, 0, 0, 0, 0, 1, 0, 1, 0, 0xFF, 0xFF, 0xFF, 0, 0, 0];
        prefix.CopyTo(_monochrome);
        BinaryPrimitives.WriteUInt16LittleEndian(_monochrome.AsSpan(sizeof(uint)), Width);
        BinaryPrimitives.WriteUInt16LittleEndian(_monochrome.AsSpan(sizeof(uint) + sizeof(ushort)), Height);
        _monochrome.AsSpan(BmpHeader.CoreLength + MonochromePaletteBytes).Fill(0x55);
    }

    /// <summary>Builds an RLE4 DIB whose absolute packets start on alternating nibble boundaries.</summary>
    private void SetupRunLength4()
    {
        ReadOnlySpan<byte> prefix = [0x28, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, BmpHeader.NibbleDepth, 0, (byte)BmpCompression.RunLength4, 0, 0, 0];
        var header = _runLength4.GetSpan(RunLength4HeaderBytes)[..RunLength4HeaderBytes];
        header.Clear();
        prefix.CopyTo(header);
        BinaryPrimitives.WriteInt32LittleEndian(header[sizeof(int)..], Width);
        BinaryPrimitives.WriteInt32LittleEndian(header[(sizeof(int) + sizeof(int))..], Height);
        ReadOnlySpan<byte> colors = [0, 0, byte.MaxValue, 0, 0, byte.MaxValue, 0, 0];
        colors.CopyTo(header[(BmpHeader.InformationLength + sizeof(uint))..]);
        _runLength4.Advance(header.Length);
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x += byte.MaxValue)
            {
                var count = Math.Min(Width - x, byte.MaxValue);
                var alignedBytes = ((count + (BmpRows.NibblesPerByte * sizeof(ushort)) - 1) / (BmpRows.NibblesPerByte * sizeof(ushort))) * sizeof(ushort);
                var packet = _runLength4.GetSpan(RunLengthCommandBytes + alignedBytes)[..(RunLengthCommandBytes + alignedBytes)];
                packet[0] = 0;
                packet[1] = (byte)count;
                packet[RunLengthCommandBytes..].Fill(0x12);
                _runLength4.Advance(packet.Length);
            }

            _runLength4.Write("\0\0"u8);
        }

        _runLength4.Write("\0\u0001"u8);
    }

    /// <summary>Builds an RLE8 BMP with two palette entries and alternating pixels.</summary>
    private void SetupRunLength8()
    {
        var indices = new byte[Width * Height];
        for (var index = 0; index < indices.Length; index++)
        {
            indices[index] = (byte)(index & 1);
        }

        BmpImages.EncodeRunLength8(indices, new(Width, Height), [0, 0, 0, 0xFF, 0xFF, 0xFF], _runLength8, CancellationToken.None);
    }
}
