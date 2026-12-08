// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures packed Gray8, RGB24 and BGRA32 TIFF decoding into reusable buffers.</summary>
public class TiffRasterBenchmarks
{
    /// <summary>The grayscale width, including a partial vector.</summary>
    private const int GrayWidth = 2_049;

    /// <summary>The grayscale page height.</summary>
    private const int GrayHeight = 257;

    /// <summary>The width of the generated blue-green-red-alpha page.</summary>
    private const int ColourWidth = 257;

    /// <summary>The height of the generated blue-green-red-alpha page.</summary>
    private const int ColourHeight = 193;

    /// <summary>The generated red-green-blue-alpha image with predicted Deflate strips.</summary>
    private readonly ArrayBufferWriter<byte> _redGreenBlueAlpha = new();

    /// <summary>The reusable packed output buffer.</summary>
    private readonly byte[] _output = new byte[GrayWidth * GrayHeight];

    /// <summary>The uncompressed 16-bit grayscale page.</summary>
    private byte[] _gray16 = [];

    /// <summary>The generated uncompressed cyan-magenta-yellow-black page.</summary>
    private byte[] _cyanMagentaYellowBlack8 = [];

    /// <summary>The independent LZW red-green-blue fixture.</summary>
    private byte[] _redGreenBlue = [];

    /// <summary>Prepares encoded inputs outside the measured operations.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _gray16 = CreateStrip(new(GrayWidth, GrayHeight), TiffPhotometric.BlackIsZero, sizeof(ushort), 1);
        _cyanMagentaYellowBlack8 = CreateStrip(new(ColourWidth, ColourHeight), TiffPhotometric.Separated, sizeof(byte), ImageSize.PixelBytes);
        _redGreenBlue = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-lzw-le.tif"));
        var pixels = new byte[ColourWidth * ColourHeight * ImageSize.PixelBytes];
        for (var index = 0; index < pixels.Length; index++)
        {
            pixels[index] = unchecked((byte)(index + (index / ColourWidth)));
        }

        TiffImages.Encode(pixels, new(ColourWidth, ColourHeight), _redGreenBlueAlpha, TiffEncodingCompression.Deflate, CancellationToken.None);
    }

    /// <summary>Normalizes 16-bit input samples to packed Gray8.</summary>
    [Benchmark]
    public void DecodeGray16() => TiffImages.OpenRaster(_gray16, 0, CancellationToken.None).Decode(_output, CancellationToken.None);

    /// <summary>Extracts high bytes from a sixteen-bit TIFF directly into packed Gray8.</summary>
    [Benchmark]
    public void DecodeGray16Truncated() => TiffImages.OpenRasterSpan(_gray16, 0, TiffRasterConversion.Truncate, CancellationToken.None).Decode(_output, CancellationToken.None);

    /// <summary>Converts eight-bit ink samples to RGB24 without rounding the products.</summary>
    [Benchmark]
    public void DecodeCyanMagentaYellowBlack8Truncated() =>
        TiffImages.OpenRasterSpan(_cyanMagentaYellowBlack8, 0, TiffRasterConversion.Truncate, CancellationToken.None).Decode(_output, CancellationToken.None);

    /// <summary>Expands LZW and reverses horizontal differencing in the packed RGB24 buffer.</summary>
    [Benchmark]
    public void DecodeRedGreenBlueLzw() => TiffImages.OpenRaster(_redGreenBlue, 0, CancellationToken.None).Decode(_output, CancellationToken.None);

    /// <summary>Inflates red-green-blue-alpha strips and swaps the red and blue channels in place.</summary>
    [Benchmark]
    public void DecodeBlueGreenRedAlphaDeflate() =>
        TiffImages.OpenRasterSpan(_redGreenBlueAlpha.WrittenSpan, 0, TiffRasterConversion.Truncate, CancellationToken.None).Decode(_output, CancellationToken.None);

    /// <summary>Builds a classic TIFF with a one-strip gray or cyan-magenta-yellow-black sample ramp.</summary>
    /// <param name="size">The generated image dimensions.</param>
    /// <param name="photometric">The grayscale or separated ink interpretation.</param>
    /// <param name="sampleBytes">The number of bytes per channel.</param>
    /// <param name="channels">The number of interleaved samples.</param>
    /// <returns>The complete TIFF.</returns>
    private static byte[] CreateStrip(ImageSize size, TiffPhotometric photometric, int sampleBytes, int channels)
    {
        const uint Signature = 0x002A4949;
        const ushort Fields = 9;
        const int Directory = sizeof(ulong);
        const int TableEnd = Directory + sizeof(ushort) + (Fields * ClassicTiffFields.EntryBytes) + sizeof(uint);
        var precision = (ushort)(sampleBytes * TiffSampleLayout.ByteBits);
        var start = channels == 1 ? TableEnd : TableEnd + (channels * sizeof(ushort));
        var length = size.Width * size.Height * channels * sampleBytes;
        var file = new byte[start + length];
        BinaryPrimitives.WriteUInt32LittleEndian(file, Signature);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(sizeof(uint)), Directory);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(Directory), Fields);
        var entry = file.AsSpan(Directory + sizeof(ushort));
        entry = ClassicTiffFields.WriteEntry(entry, TiffTag.Width, TiffFieldType.Long, 1, (uint)size.Width);
        entry = ClassicTiffFields.WriteEntry(entry, TiffTag.Height, TiffFieldType.Long, 1, (uint)size.Height);
        entry = ClassicTiffFields.WriteEntry(entry, TiffTag.BitsPerSample, TiffFieldType.Short, (uint)channels, channels == 1 ? precision : (uint)TableEnd);
        entry = ClassicTiffFields.WriteEntry(entry, TiffTag.Compression, TiffFieldType.Short, 1, TiffCompression.Uncompressed);
        entry = ClassicTiffFields.WriteEntry(entry, TiffTag.Photometric, TiffFieldType.Short, 1, (uint)photometric);
        entry = ClassicTiffFields.WriteEntry(entry, TiffTag.StripOffsets, TiffFieldType.Long, 1, (uint)start);
        entry = ClassicTiffFields.WriteEntry(entry, TiffTag.SamplesPerPixel, TiffFieldType.Short, 1, (uint)channels);
        entry = ClassicTiffFields.WriteEntry(entry, TiffTag.RowsPerStrip, TiffFieldType.Long, 1, (uint)size.Height);
        _ = ClassicTiffFields.WriteEntry(entry, TiffTag.StripByteCounts, TiffFieldType.Long, 1, (uint)length);
        for (var offset = TableEnd; offset < start; offset += sizeof(ushort))
        {
            BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(offset), precision);
        }

        FillSamples(file.AsSpan(start), sampleBytes);
        return file;
    }

    /// <summary>Fills all stored samples with a repeatable ramp.</summary>
    /// <param name="samples">The encoded strip bytes.</param>
    /// <param name="sampleBytes">The number of bytes per sample.</param>
    private static void FillSamples(Span<byte> samples, int sampleBytes)
    {
        if (sampleBytes == sizeof(ushort))
        {
            for (var offset = 0; offset < samples.Length; offset += sizeof(ushort))
            {
                BinaryPrimitives.WriteUInt16LittleEndian(samples[offset..], unchecked((ushort)(offset / sizeof(ushort))));
            }

            return;
        }

        for (var offset = 0; offset < samples.Length; offset++)
        {
            samples[offset] = unchecked((byte)(offset + (offset / ColourWidth)));
        }
    }
}
