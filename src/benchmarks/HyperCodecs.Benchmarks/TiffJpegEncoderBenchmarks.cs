// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures compression-7 writing with shared tables and multiple JPEG strips or tiles.</summary>
public class TiffJpegEncoderBenchmarks
{
    /// <summary>The test dimensions, including partial minimum coded units and a partial last strip.</summary>
    private static readonly ImageSize Size = new(513, 257);

    /// <summary>The tile frame size for the strided input path.</summary>
    private static readonly ImageSize TileSize = new(128, 64);

    /// <summary>The writer reused across operations.</summary>
    private readonly ArrayBufferWriter<byte> _output = new(Size.RedGreenBlueAlphaByteCount);

    /// <summary>The argument pixels for the selected profile.</summary>
    private byte[] _pixels = [];

    /// <summary>Gets or sets whether to write gray rather than 4:2:0 color.</summary>
    [Params(false, true)]
    public bool Gray { get; set; }

    /// <summary>Gets or sets the JPEG quantisation quality.</summary>
    [Params(75, 90)]
    public int Quality { get; set; }

    /// <summary>Prepares a synthetic raster with smooth regions and sharp edges.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Blue = 2;
        const int Period = 16;
        var channels = Gray ? 1 : ImageSize.PixelBytes;
        _pixels = new byte[Size.Width * Size.Height * channels];
        for (var y = 0; y < Size.Height; y++)
        {
            for (var x = 0; x < Size.Width; x++)
            {
                var pixel = _pixels.AsSpan(((y * Size.Width) + x) * channels, channels);
                pixel[0] = (byte)(x + (y * (x / Period)));
                if (Gray)
                {
                    continue;
                }

                pixel[1] = (byte)(y + x);
                pixel[Blue] = (byte)(x * (y / Period));
                pixel[ImageSize.PixelBytes - 1] = byte.MaxValue;
            }
        }

        _ = Encode();
    }

    /// <summary>Encodes one page into the retained output writer.</summary>
    /// <returns>The TIFF's encoded length.</returns>
    [Benchmark]
    public int Encode()
    {
        _output.ResetWrittenCount();
        if (Gray)
        {
            TiffImages.EncodeJpegGray(_pixels, Size, _output, Quality, CancellationToken.None);
        }
        else
        {
            TiffImages.EncodeJpeg(_pixels, Size, _output, Quality, JpegChromaSubsampling.Yuv420, CancellationToken.None);
        }

        return _output.WrittenCount;
    }

    /// <summary>Encodes independent tiles directly from a strided page.</summary>
    /// <returns>The TIFF's encoded length.</returns>
    [Benchmark]
    public int EncodeTiles()
    {
        _output.ResetWrittenCount();
        if (Gray)
        {
            TiffImages.EncodeJpegGrayTiles(_pixels, Size, TileSize, _output, Quality, CancellationToken.None);
        }
        else
        {
            TiffImages.EncodeJpegTiles(_pixels, Size, TileSize, _output, Quality, JpegChromaSubsampling.Yuv420, CancellationToken.None);
        }

        return _output.WrittenCount;
    }
}
