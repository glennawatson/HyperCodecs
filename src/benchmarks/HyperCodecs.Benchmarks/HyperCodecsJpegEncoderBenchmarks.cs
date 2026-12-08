// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Benchmarks;

/// <summary>Encodes generated rasters at thumbnail, odd document and larger preview sizes.</summary>
public class HyperCodecsJpegEncoderBenchmarks
{
    /// <summary>A thumbnail covering complete coefficient blocks.</summary>
    private const int Thumbnail = 64;

    /// <summary>An odd image side that includes partial blocks.</summary>
    private const int OddDocument = 257;

    /// <summary>A larger preview square.</summary>
    private const int Preview = 1024;

    /// <summary>The random seed for the deterministic blue detail channel.</summary>
    private const int NoiseSeed = 0x871;

    /// <summary>The quality for configurable sampling profiles.</summary>
    private const int DocumentQuality = 75;

    /// <summary>The interval used for periodic restart markers in the larger images.</summary>
    private const int RestartInterval = 16;

    /// <summary>The number of bytes per tightly packed RGB pixel.</summary>
    private const int RedGreenBlueBytes = JpegEncoderLayout.RedGreenBlue24Bytes;

    /// <summary>The index shared by the red channel of BGRA and the blue channel of RGBA.</summary>
    private const int LastColour = RedGreenBlueBytes - 1;

    /// <summary>The encoded output storage retained across invocations.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>The input RGBA raster at the current benchmark size.</summary>
    private byte[] _pixels = [];

    /// <summary>The single-byte raster at the current benchmark size.</summary>
    private byte[] _gray = [];

    /// <summary>The seeded detail channel as an independent grayscale raster.</summary>
    private byte[] _detailedGray = [];

    /// <summary>The packed RGB benchmark input.</summary>
    private byte[] _threeBytePixels = [];

    /// <summary>The input with a mixture of opaque and partial alpha samples.</summary>
    private byte[] _mattePixels = [];

    /// <summary>The BGRA input with all alpha samples set to full.</summary>
    private byte[] _opaquePixels = [];

    /// <summary>Gets or sets the tested width and height in pixels.</summary>
    [Params(Thumbnail, OddDocument, Preview)]
    public int Side { get; set; }

    /// <summary>Creates a fixed raster with gradients and detail without tracking a fixture.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var size = new ImageSize(Side, Side);
        _pixels = new byte[size.RedGreenBlueAlphaByteCount];
        _gray = new byte[Side * Side];
        _detailedGray = new byte[_gray.Length];
        new SeededRandom(NoiseSeed).NextBytes(_pixels);
        for (var y = 0; y < Side; y++)
        {
            for (var x = 0; x < Side; x++)
            {
                var offset = ((y * Side) + x) * ImageSize.PixelBytes;
                _pixels[offset] = (byte)((x * byte.MaxValue) / Math.Max(1, Side - 1));
                _pixels[offset + 1] = (byte)((y * byte.MaxValue) / Math.Max(1, Side - 1));
                _gray[(y * Side) + x] = _pixels[offset + 1];
                _detailedGray[(y * Side) + x] = _pixels[offset + LastColour];
            }
        }

        SetUpPackedPixels();
    }

    /// <summary>Encodes the complete image while reusing the caller's output storage.</summary>
    /// <returns>The number of JPEG bytes written.</returns>
    [Benchmark]
    public int EncodeJpeg()
    {
        _output.ResetWrittenCount();
        JpegEncoder.Encode(_pixels, new(Side, Side), _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Encodes all luminance and half the horizontal chrominance samples.</summary>
    /// <returns>The number of JPEG bytes written.</returns>
    [Benchmark]
    public int EncodeJpeg422()
    {
        _output.ResetWrittenCount();
        JpegEncoder.Encode(_pixels, new(Side, Side), DocumentQuality, JpegChromaSubsampling.Yuv422, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Encodes all luminance and one chroma sample per two-by-two box.</summary>
    /// <returns>The number of JPEG bytes written.</returns>
    [Benchmark]
    public int EncodeJpeg420()
    {
        _output.ResetWrittenCount();
        JpegEncoder.Encode(_pixels, new(Side, Side), DocumentQuality, JpegChromaSubsampling.Yuv420, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Encodes 4:2:0 with periodic restart intervals.</summary>
    /// <returns>The number of JPEG bytes written.</returns>
    [Benchmark]
    public int EncodeJpeg420WithRestarts() => Encode420WithRestartInterval(RestartInterval);

    /// <summary>Encodes 4:2:0 with a restart between every pair of coded units.</summary>
    /// <returns>The number of JPEG bytes written.</returns>
    [Benchmark]
    public int EncodeJpeg420WithFrequentRestarts() => Encode420WithRestartInterval(1);

    /// <summary>Builds image-specific Huffman tables for a 4:2:0 scan.</summary>
    /// <returns>The number of JPEG bytes written.</returns>
    [Benchmark]
    public int EncodeJpeg420OptimizedHuffman()
    {
        _output.ResetWrittenCount();
        var options = new JpegEncodingOptions(DocumentQuality, 0) { OptimizeHuffman = true };
        JpegEncoder.Encode(_pixels, new(Side, Side), options, JpegChromaSubsampling.Yuv420, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Writes a 4:2:0 progressive JPEG using the Annex K tables.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodeJpeg420Progressive()
    {
        _output.ResetWrittenCount();
        var options = new JpegEncodingOptions(DocumentQuality, 0) { Progressive = true };
        JpegEncoder.Encode(_pixels, new(Side, Side), options, JpegChromaSubsampling.Yuv420, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Writes a 4:2:0 progressive JPEG with optimized Huffman tables and EOB runs.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodeJpeg420ProgressiveOptimized()
    {
        _output.ResetWrittenCount();
        var options = new JpegEncodingOptions(DocumentQuality, 0) { Progressive = true, OptimizeHuffman = true };
        JpegEncoder.Encode(_pixels, new(Side, Side), options, JpegChromaSubsampling.Yuv420, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Writes a 4:2:0 progressive JPEG with one refinement pass and the Annex K Huffman tables.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodeJpeg420SuccessiveApproximation()
    {
        _output.ResetWrittenCount();
        var options = new JpegEncodingOptions(DocumentQuality, 0) { Progressive = true, SuccessiveApproximationBits = 1 };
        JpegEncoder.Encode(_pixels, new(Side, Side), options, JpegChromaSubsampling.Yuv420, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Writes two 4:2:0 refinement passes with image-specific Huffman tables.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodeJpeg420SuccessiveApproximationOptimized()
    {
        const int RefinementBits = 2;
        _output.ResetWrittenCount();
        var options = new JpegEncodingOptions(DocumentQuality, 0) { Progressive = true, OptimizeHuffman = true, SuccessiveApproximationBits = RefinementBits };
        JpegEncoder.Encode(_pixels, new(Side, Side), options, JpegChromaSubsampling.Yuv420, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Encodes one-byte grayscale pixels without expanding them.</summary>
    /// <returns>The number of JPEG bytes written.</returns>
    [Benchmark]
    public int EncodeJpegGray()
    {
        _output.ResetWrittenCount();
        JpegEncoder.EncodeGray(_gray, new(Side, Side), DocumentQuality, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Builds image-specific Huffman tables for a single grayscale plane.</summary>
    /// <returns>The number of JPEG bytes written.</returns>
    [Benchmark]
    public int EncodeJpegGrayOptimizedHuffman()
    {
        _output.ResetWrittenCount();
        var options = new JpegEncodingOptions(DocumentQuality, 0) { OptimizeHuffman = true };
        JpegEncoder.EncodeGray(_gray, new(Side, Side), options, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Builds image-specific tables for a grayscale plane with dense transform coefficients.</summary>
    /// <returns>The number of JPEG bytes written.</returns>
    [Benchmark]
    public int EncodeJpegDetailedGrayOptimizedHuffman()
    {
        _output.ResetWrittenCount();
        var options = new JpegEncodingOptions(DocumentQuality, 0) { OptimizeHuffman = true };
        JpegEncoder.EncodeGray(_detailedGray, new(Side, Side), options, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Writes progressive VGA-style gradients with long runs of empty detail bands.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodeJpegGrayProgressiveOptimized()
    {
        _output.ResetWrittenCount();
        var options = new JpegEncodingOptions(DocumentQuality, 0) { Progressive = true, OptimizeHuffman = true };
        JpegEncoder.EncodeGray(_gray, new(Side, Side), options, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Writes progressive grayscale with dense detail bands.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodeJpegDetailedGrayProgressiveOptimized()
    {
        _output.ResetWrittenCount();
        var options = new JpegEncodingOptions(DocumentQuality, 0) { Progressive = true, OptimizeHuffman = true };
        JpegEncoder.EncodeGray(_detailedGray, new(Side, Side), options, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Writes two optimized refinement passes over a dense grayscale raster.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodeJpegDetailedGraySuccessiveApproximationOptimized()
    {
        const int RefinementBits = 2;
        _output.ResetWrittenCount();
        var options = new JpegEncodingOptions(DocumentQuality, 0) { Progressive = true, OptimizeHuffman = true, SuccessiveApproximationBits = RefinementBits };
        JpegEncoder.EncodeGray(_detailedGray, new(Side, Side), options, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Encodes RGB24 directly, without an expanded four-byte raster.</summary>
    /// <returns>The number of JPEG bytes written.</returns>
    [Benchmark]
    public int EncodeJpegRedGreenBlue24()
    {
        _output.ResetWrittenCount();
        JpegEncoder.EncodeRedGreenBlue24(_threeBytePixels, new(Side, Side), DocumentQuality, JpegChromaSubsampling.Yuv420, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Encodes BGRA with a range of alpha values, compositing over white.</summary>
    /// <returns>The number of JPEG bytes written.</returns>
    [Benchmark]
    public int EncodeJpegBlueGreenRedAlpha32()
    {
        _output.ResetWrittenCount();
        JpegEncoder.EncodeBlueGreenRedAlpha32(_mattePixels, new(Side, Side), DocumentQuality, JpegChromaSubsampling.Yuv420, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Encodes opaque BGRA without blending any pixels.</summary>
    /// <returns>The number of JPEG bytes written.</returns>
    [Benchmark]
    public int EncodeJpegBlueGreenRedAlpha32Opaque()
    {
        _output.ResetWrittenCount();
        JpegEncoder.EncodeBlueGreenRedAlpha32(_opaquePixels, new(Side, Side), DocumentQuality, JpegChromaSubsampling.Yuv420, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Encodes all four ink planes at their original resolution.</summary>
    /// <returns>The number of JPEG bytes written.</returns>
    [Benchmark]
    public int EncodeJpegCyanMagentaYellowBlack32()
    {
        _output.ResetWrittenCount();
        JpegEncoder.EncodeCyanMagentaYellowBlack32(_pixels, new(Side, Side), DocumentQuality, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Encodes YCCK without reducing the chroma resolution.</summary>
    /// <returns>The number of JPEG bytes written.</returns>
    [Benchmark]
    public int EncodeJpegLumaChromaBlack444() => EncodeLumaChromaBlack(JpegChromaSubsampling.Yuv444);

    /// <summary>Encodes YCCK with half-resolution chroma on the horizontal axis.</summary>
    /// <returns>The number of JPEG bytes written.</returns>
    [Benchmark]
    public int EncodeJpegLumaChromaBlack422() => EncodeLumaChromaBlack(JpegChromaSubsampling.Yuv422);

    /// <summary>Encodes YCCK with half-resolution chroma on both axes.</summary>
    /// <returns>The number of JPEG bytes written.</returns>
    [Benchmark]
    public int EncodeJpegLumaChromaBlack420() => EncodeLumaChromaBlack(JpegChromaSubsampling.Yuv420);

    /// <summary>Encodes transformed ink with the selected resolution and reused output.</summary>
    /// <param name="subsampling">The chroma sampling profile.</param>
    /// <returns>The number of JPEG bytes written.</returns>
    private int EncodeLumaChromaBlack(JpegChromaSubsampling subsampling)
    {
        _output.ResetWrittenCount();
        JpegEncoder.EncodeLumaChromaBlack(_pixels, new(Side, Side), DocumentQuality, subsampling, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Encodes shared 4:2:0 input at the selected restart interval.</summary>
    /// <param name="interval">The number of coded units per restart interval.</param>
    /// <returns>The number of JPEG bytes written.</returns>
    private int Encode420WithRestartInterval(int interval)
    {
        _output.ResetWrittenCount();
        var options = new JpegEncodingOptions(DocumentQuality, interval);
        JpegEncoder.Encode(_pixels, new(Side, Side), options, JpegChromaSubsampling.Yuv420, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Builds the packed inputs from the same generated colour samples.</summary>
    private void SetUpPackedPixels()
    {
        _threeBytePixels = new byte[Side * Side * RedGreenBlueBytes];
        _mattePixels = new byte[_pixels.Length];
        _opaquePixels = new byte[_pixels.Length];
        for (var offset = 0; offset < _pixels.Length; offset += ImageSize.PixelBytes)
        {
            _pixels.AsSpan(offset, RedGreenBlueBytes).CopyTo(_threeBytePixels.AsSpan(offset / ImageSize.PixelBytes * RedGreenBlueBytes));
            _mattePixels[offset] = _pixels[offset + LastColour];
            _mattePixels[offset + 1] = _pixels[offset + 1];
            _mattePixels[offset + LastColour] = _pixels[offset];
            _mattePixels[offset + RedGreenBlueBytes] = _pixels[offset + RedGreenBlueBytes];
            _mattePixels.AsSpan(offset, RedGreenBlueBytes).CopyTo(_opaquePixels.AsSpan(offset));
            _opaquePixels[offset + RedGreenBlueBytes] = byte.MaxValue;
        }
    }
}
