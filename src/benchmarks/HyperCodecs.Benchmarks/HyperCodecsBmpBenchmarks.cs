// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Bmp;

namespace HyperCodecs.Benchmarks;

/// <summary>Decodes 24-bit BMP rows with padding into a reused RGBA buffer.</summary>
public class HyperCodecsBmpBenchmarks
{
    /// <summary>The odd width leaves padding at the end of stored rows.</summary>
    private const int Width = 257;

    /// <summary>The sample image height.</summary>
    private const int Height = 193;

    /// <summary>The stored byte width of an aligned row.</summary>
    private const int RowStride = (((Width * BmpBlueGreenRedRows.BlueGreenRedBytes) + sizeof(uint) - 1) / sizeof(uint)) * sizeof(uint);

    /// <summary>The BMP header followed by the information header.</summary>
    private const int PixelOffset = BmpFileHeader.Length + BmpHeader.InformationLength;

    /// <summary>The byte offset of the pixel pointer in a BMP header.</summary>
    private const int PixelPointer = 10;

    /// <summary>The height field offset in the info header.</summary>
    private const int HeightField = 8;

    /// <summary>The planes field offset in the info header.</summary>
    private const int PlanesField = 12;

    /// <summary>The bit depth field offset in the info header.</summary>
    private const int DepthField = 14;

    /// <summary>The caller-owned input image.</summary>
    private readonly byte[] _source = new byte[PixelOffset + (RowStride * Height)];

    /// <summary>The reused packed output.</summary>
    private readonly byte[] _pixels = new byte[Width * Height * ImageSize.PixelBytes];

    /// <summary>The 32-bit bitmap with masks that require a byte permutation.</summary>
    private byte[] _masked = [];

    /// <summary>Builds an uncompressed bottom-up BMP with a repeatable byte pattern.</summary>
    [GlobalSetup]
    public void Setup()
    {
        "BM"u8.CopyTo(_source);
        BinaryPrimitives.WriteInt32LittleEndian(_source.AsSpan(sizeof(ushort)), _source.Length);
        BinaryPrimitives.WriteInt32LittleEndian(_source.AsSpan(PixelPointer), PixelOffset);
        var dib = _source.AsSpan(BmpFileHeader.Length);
        BinaryPrimitives.WriteInt32LittleEndian(dib, BmpHeader.InformationLength);
        BinaryPrimitives.WriteInt32LittleEndian(dib[sizeof(uint)..], Width);
        BinaryPrimitives.WriteInt32LittleEndian(dib[HeightField..], Height);
        BinaryPrimitives.WriteUInt16LittleEndian(dib[PlanesField..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(dib[DepthField..], BmpHeader.BlueGreenRedDepth);
        for (var index = PixelOffset; index < _source.Length; index++)
        {
            _source[index] = unchecked((byte)index);
        }

        _masked = SetupMasked();
    }

    /// <summary>Decodes the complete BMP file into the caller-owned output.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodeBmp()
    {
        _ = BmpImages.Decode(_source, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Writes compact RGB without expanding the padded 24-bit source to RGBA.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodeImportRedGreenBlue24()
    {
        BmpImages.OpenRaster(_source, CancellationToken.None).Decode(_pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Permutes the masked byte channels into straight BGRA without staging a raster.</summary>
    /// <returns>The first blue sample.</returns>
    [Benchmark]
    public byte DecodeImportBlueGreenRedAlpha32()
    {
        BmpImages.OpenRaster(_masked, CancellationToken.None).Decode(_pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Converts one padded BGR row with scalar instructions only.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodeBmpRowScalar()
    {
        BmpBlueGreenRedRows.Decode(_source.AsSpan(PixelOffset, RowStride), _pixels.AsSpan(0, Width * ImageSize.PixelBytes), BmpBlueGreenRedRows.BlueGreenRedBytes, vectorize: false);
        return _pixels[0];
    }

    /// <summary>Converts the same row using a SIMD byte shuffle when supported.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodeBmpRowVector()
    {
        BmpBlueGreenRedRows.Decode(
            _source.AsSpan(PixelOffset, RowStride),
            _pixels.AsSpan(0, Width * ImageSize.PixelBytes),
            BmpBlueGreenRedRows.BlueGreenRedBytes,
            BmpBlueGreenRedRows.IsShuffleAccelerated);
        return _pixels[0];
    }

    /// <summary>Creates a valid V4 bitmap whose red and blue masks require a permutation.</summary>
    /// <returns>The owned file bytes.</returns>
    private byte[] SetupMasked()
    {
        const int MaskOffset = BmpFileHeader.Length + BmpHeader.InformationLength;
        const uint RedMask = 0x000000FF;
        const uint BlueMask = 0x00FF0000;
        var writer = new ArrayBufferWriter<byte>();
        for (var index = 0; index < _pixels.Length; index++)
        {
            _pixels[index] = unchecked((byte)index);
        }

        BmpEncoder.Encode(_pixels, new(Width, Height), writer, CancellationToken.None);
        var result = writer.WrittenSpan.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(MaskOffset), RedMask);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(MaskOffset + sizeof(ulong)), BlueMask);
        return result;
    }
}
