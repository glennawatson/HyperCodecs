// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures KTX 1 and 2 encoders and raw, SIMD-converted, and supercompressed readers.</summary>
public class KtxImageBenchmarks
{
    /// <summary>The specified raster width for this layout.</summary>
    private const int RasterWidth = 513;

    /// <summary>The specified raster height for this layout.</summary>
    private const int RasterHeight = 384;

    /// <summary>The specified writer allowance for this layout.</summary>
    private const int WriterAllowance = 512;

    /// <summary>The byte offset of the ktx1 format field.</summary>
    private const int Ktx1FormatOffset = 24;

    /// <summary>The specified ktx1 header bytes for this layout.</summary>
    private const int Ktx1HeaderBytes = 96;

    /// <summary>The specified ktx2 header bytes for this layout.</summary>
    private const int Ktx2HeaderBytes = 220;

    /// <summary>The byte offset of the ktx2 scheme field.</summary>
    private const int Ktx2SchemeOffset = 44;

    /// <summary>The byte offset of the ktx2 stored length field.</summary>
    private const int Ktx2StoredLengthOffset = 88;

    /// <summary>The byte offset of the ktx2 orientation field.</summary>
    private const int Ktx2OrientationOffset = 215;

    /// <summary>The byte offset of the blue field.</summary>
    private const int BlueOffset = 2;

    /// <summary>The byte offset of the alpha field.</summary>
    private const int AlphaOffset = 3;

    /// <summary>The specified bgra format for this layout.</summary>
    private const uint BlueGreenRedAlphaFormat = 0x80E1;

    /// <summary>The specified zlib scheme for this layout.</summary>
    private const uint ZlibScheme = 3;

    /// <summary>The KTX 2 scheme for Zstandard compression.</summary>
    private const uint ZstandardScheme = 2;

    /// <summary>The benchmark image dimensions.</summary>
    private static readonly ImageSize Size = new(RasterWidth, RasterHeight);

    /// <summary>The reusable output writer.</summary>
    private readonly ArrayBufferWriter<byte> _writer = new(Size.RedGreenBlueAlphaByteCount + WriterAllowance);

    /// <summary>The packed source pixels.</summary>
    private readonly byte[] _pixels = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>The reusable decoded pixel buffer.</summary>
    private readonly byte[] _decoded = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>The uncompressed KTX 1 input file.</summary>
    private byte[] _version1 = [];

    /// <summary>The uncompressed KTX 2 input file.</summary>
    private byte[] _version2 = [];

    /// <summary>The KTX 1 file using BGRA texel order.</summary>
    private byte[] _blueGreenRedAlpha = [];

    /// <summary>The KTX 2 file with horizontal reflection metadata.</summary>
    private byte[] _reflected = [];

    /// <summary>The KTX 2 file using zlib supercompression.</summary>
    private byte[] _zlib = [];

    /// <summary>The KTX 2 file with a multi-block Zstandard mip.</summary>
    private byte[] _zstandard = [];

    /// <summary>Prepares asymmetric pixels and all read fixtures outside the timed operations.</summary>
    [GlobalSetup]
    public void Setup()
    {
        for (var offset = 0; offset < _pixels.Length; offset += ImageSize.PixelBytes)
        {
            var pixel = offset / ImageSize.PixelBytes;
            var row = pixel / RasterWidth;
            var column = pixel % RasterWidth;
            _pixels[offset] = unchecked((byte)column);
            _pixels[offset + 1] = unchecked((byte)row);
            _pixels[offset + BlueOffset] = unchecked((byte)(column ^ row));
            _pixels[offset + AlphaOffset] = unchecked((byte)(row + column));
        }

        _ = EncodeVersion1();
        _version1 = _writer.WrittenSpan.ToArray();
        _ = EncodeVersion2();
        _version2 = _writer.WrittenSpan.ToArray();
        _blueGreenRedAlpha = MakeBlueGreenRedAlpha(_version1);
        _reflected = [.. _version2];
        _reflected[Ktx2OrientationOffset] = (byte)'l';
        _reflected[Ktx2OrientationOffset + 1] = (byte)'u';
        _zlib = MakeZlib(_version2);
        _zstandard = MakeZstandard(_version2);
        _ = DecodeVersion2Zstandard();
        _ = EncodeVersion2Zstandard();
    }

    /// <summary>Writes KTX 1 header, orientation metadata, and pixel rows to a reused buffer.</summary>
    /// <returns>The encoded length.</returns>
    [Benchmark]
    public int EncodeVersion1()
    {
        _writer.ResetWrittenCount();
        KtxImages.EncodeVersion1(_pixels, Size, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }

    /// <summary>Writes KTX 2 header, level index, data format descriptor, and pixels to a reused buffer.</summary>
    /// <returns>The encoded length.</returns>
    [Benchmark]
    public int EncodeVersion2()
    {
        _writer.ResetWrittenCount();
        KtxImages.EncodeVersion2(_pixels, Size, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }

    /// <summary>Writes a Zstandard-supercompressed KTX 2 raster into the reused writer.</summary>
    /// <returns>The encoded texture length.</returns>
    [Benchmark]
    public int EncodeVersion2Zstandard()
    {
        _writer.ResetWrittenCount();
        KtxImages.EncodeVersion2Zstandard(_pixels, Size, KtxTextureEncoding.RedGreenBlueAlpha8, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }

    /// <summary>Reads a KTX 1 raster already in the destination channel order.</summary>
    /// <returns>The decoded dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeVersion1RedGreenBlueAlpha() => KtxImages.Decode(_version1, _decoded, CancellationToken.None);

    /// <summary>Reads KTX 1 BGRA rows, including the scalar tail after SIMD shuffling.</summary>
    /// <returns>The decoded dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeVersion1BlueGreenRedAlpha() => KtxImages.Decode(_blueGreenRedAlpha, _decoded, CancellationToken.None);

    /// <summary>Reads uncompressed KTX 2 pixels using the direct-copy path.</summary>
    /// <returns>The decoded dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeVersion2RedGreenBlueAlpha() => KtxImages.Decode(_version2, _decoded, CancellationToken.None);

    /// <summary>Reads KTX 2 scanlines with both axes reversed.</summary>
    /// <returns>The decoded dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeVersion2Reflected() => KtxImages.Decode(_reflected, _decoded, CancellationToken.None);

    /// <summary>Inflates a zlib-compressed KTX 2 mip directly into the output image.</summary>
    /// <returns>The decoded dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeVersion2Zlib() => KtxImages.Decode(_zlib, _decoded, CancellationToken.None);

    /// <summary>Decodes a multi-block Zstandard mip directly into the reused output raster.</summary>
    /// <returns>The decoded dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeVersion2Zstandard() => KtxImages.Decode(_zstandard, _decoded, CancellationToken.None);

    /// <summary>Creates a KTX 1 texture with a BGRA transfer layout.</summary>
    /// <param name="version1">A KTX 1 straight RGBA8 texture.</param>
    /// <returns>The texture in BGRA order.</returns>
    private static byte[] MakeBlueGreenRedAlpha(byte[] version1)
    {
        byte[] result = [.. version1];
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(Ktx1FormatOffset), BlueGreenRedAlphaFormat);
        for (var offset = Ktx1HeaderBytes; offset < result.Length; offset += ImageSize.PixelBytes)
        {
            result[offset] = version1[offset + BlueOffset];
            result[offset + BlueOffset] = version1[offset];
        }

        return result;
    }

    /// <summary>Builds a zlib-compressed mip for the reader benchmark.</summary>
    /// <param name="version2">An uncompressed KTX 2 texture.</param>
    /// <returns>The zlib-supercompressed counterpart.</returns>
    private static byte[] MakeZlib(byte[] version2)
    {
        using var stream = new MemoryStream();
        stream.Write(version2.AsSpan(0, Ktx2HeaderBytes));
        using (var zlib = new ZLibStream(stream, CompressionLevel.Fastest, leaveOpen: true))
        {
            zlib.Write(version2.AsSpan(Ktx2HeaderBytes));
        }

        var file = stream.ToArray();
        SetSupercompression(file, ZlibScheme);
        return file;
    }

    /// <summary>Builds a KTX 2 texture from an independently compressed 513-by-384 RGBA raster.</summary>
    /// <param name="version2">The same-size uncompressed texture supplying its header and format descriptor.</param>
    /// <returns>The complete Zstandard-supercompressed KTX 2 file.</returns>
    private static byte[] MakeZstandard(byte[] version2)
    {
        const string ZstandardFrame = "28B52FFDA400060C0064000020259943FF0100F9FFE78E084C000008250100FC"
            + "FF3910024C000008250100FCFF3910024C000008250100FCFF3910024C000008"
            + "250100FCFF3910024C000008250100FCFF39100245000008250100FCFD4008C6E2C4F5";
        var encoded = Convert.FromHexString(ZstandardFrame);
        var file = new byte[Ktx2HeaderBytes + encoded.Length];
        version2.AsSpan(0, Ktx2HeaderBytes).CopyTo(file);
        encoded.CopyTo(file.AsSpan(Ktx2HeaderBytes));
        SetSupercompression(file, ZstandardScheme);
        return file;
    }

    /// <summary>Updates the supercompression identifier and the stored size of a prepared level.</summary>
    /// <param name="file">The KTX 2 header followed by the compressed level.</param>
    /// <param name="scheme">The supercompression identifier.</param>
    private static void SetSupercompression(byte[] file, uint scheme)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(Ktx2SchemeOffset), scheme);
        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(Ktx2StoredLengthOffset), (ulong)(file.Length - Ktx2HeaderBytes));
    }
}
