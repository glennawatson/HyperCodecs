// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures classic TIFF luma-chroma sampling and strip compression with a reused destination.</summary>
public class TiffLumaChromaEncoderBenchmarks
{
    /// <summary>The source geometry, divisible by the tested factors.</summary>
    private static readonly ImageSize Size = new(512, 256);

    /// <summary>The reusable forward-only TIFF writer.</summary>
    private readonly ArrayBufferWriter<byte> _output = new(Size.RedGreenBlueAlphaByteCount);

    /// <summary>The prepared red-green-blue-alpha test raster.</summary>
    private byte[] _pixels = [];

    /// <summary>Gets or sets the chroma spacing.</summary>
    [Params(TiffChromaSubsampling.Full, TiffChromaSubsampling.HalfBoth, TiffChromaSubsampling.QuarterBoth)]
    public TiffChromaSubsampling Subsampling { get; set; }

    /// <summary>Gets or sets the codec used by each strip.</summary>
    [Params(TiffEncodingCompression.Uncompressed, TiffEncodingCompression.Lzw, TiffEncodingCompression.Deflate)]
    public TiffEncodingCompression Compression { get; set; }

    /// <summary>Prepares synthetic colors with smooth and changing regions.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int BlueChannel = 2;
        const int StripeWidth = 32;
        const int StripeHeight = 16;
        _pixels = new byte[Size.RedGreenBlueAlphaByteCount];
        for (var y = 0; y < Size.Height; y++)
        {
            for (var x = 0; x < Size.Width; x++)
            {
                var pixel = _pixels.AsSpan(((y * Size.Width) + x) * ImageSize.PixelBytes);
                pixel[0] = (byte)(x + y);
                pixel[1] = (byte)((x / StripeWidth) * y);
                pixel[BlueChannel] = (byte)((y / StripeHeight) * x);
                pixel[ImageSize.PixelBytes - 1] = byte.MaxValue;
            }
        }

        _ = Encode();
    }

    /// <summary>Converts and writes the complete TIFF to an existing buffer.</summary>
    /// <returns>The size of the TIFF.</returns>
    [Benchmark]
    public int Encode()
    {
        _output.ResetWrittenCount();
        TiffImages.EncodeLumaChroma(_pixels, Size, _output, Subsampling, Compression, CancellationToken.None);
        return _output.WrittenCount;
    }
}
