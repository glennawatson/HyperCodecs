// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Benchmarks;

/// <summary>Writes PNG directly from padded input rows with reused output storage.</summary>
public class HyperCodecsPngRasterBenchmarks
{
    /// <summary>An odd width that exercises SIMD tails.</summary>
    private const int Width = 1_921;

    /// <summary>The number of input rows.</summary>
    private const int Height = 257;

    /// <summary>The source dimensions.</summary>
    private static readonly ImageSize RasterSize = new(Width, Height);

    /// <summary>Reused encoded output storage.</summary>
    private readonly ArrayBufferWriter<byte> _destination = new();

    /// <summary>The input bytes in the selected layout.</summary>
    private byte[] _pixels = [];

    /// <summary>The number of input bytes between rows.</summary>
    private int _stride;

    /// <summary>Gets or sets the source sample order.</summary>
    [ParamsAllValues]
    public PngInputLayout Layout { get; set; }

    /// <summary>Gets or sets whether the scanlines are written in Adam7 order.</summary>
    [Params(false, true)]
    public bool Interlaced { get; set; }

    /// <summary>Creates a repeatable gradient with mixed opaque and translucent blocks.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int RowAlignment = 32;
        var pixelBytes = Layout switch
        {
            PngInputLayout.Gray8 => 1,
            PngInputLayout.GrayAlpha8 => sizeof(ushort),
            PngInputLayout.RedGreenBlue24 => PackedRedGreenBlueSamples.PixelBytes,
            _ => ImageSize.PixelBytes,
        };
        _stride = ((Width * pixelBytes) + RowAlignment - 1) & -RowAlignment;
        _pixels = new byte[_stride * Height];
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                FillPixel(_pixels.AsSpan((y * _stride) + (x * pixelBytes), pixelBytes), x, y, Layout);
            }
        }
    }

    /// <summary>Appends one complete 8-bit PNG.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodeRaster()
    {
        _destination.ResetWrittenCount();
        PngEncoder.Encode(_pixels, RasterSize, _stride, Layout, Interlaced, _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }

    /// <summary>Fills a pixel with a deterministic pattern in its input layout.</summary>
    /// <param name="pixel">The destination input pixel.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <param name="layout">The input colour and alpha ordering.</param>
    private static void FillPixel(Span<byte> pixel, int x, int y, PngInputLayout layout)
    {
        const int Blue = 2;
        const int Alpha = 3;
        const int AlphaPeriod = 64;
        const int AlphaBlock = 16;
        var alpha = x % AlphaPeriod < AlphaBlock ? (byte)(x ^ y) : byte.MaxValue;
        var value = (byte)(x + y);
        switch (layout)
        {
            case PngInputLayout.Gray8:
            {
                pixel[0] = value;
                break;
            }

            case PngInputLayout.GrayAlpha8:
            {
                pixel[0] = value;
                pixel[1] = alpha;
                break;
            }

            case PngInputLayout.PremultipliedBlueGreenRedAlpha8:
            {
                pixel[0] = (byte)((value * alpha) / byte.MaxValue);
                pixel[1] = (byte)(((byte)y * alpha) / byte.MaxValue);
                pixel[Blue] = (byte)(((byte)x * alpha) / byte.MaxValue);
                pixel[Alpha] = alpha;
                break;
            }

            default:
            {
                pixel[0] = (byte)x;
                pixel[1] = (byte)y;
                pixel[Blue] = value;
                if (pixel.Length == ImageSize.PixelBytes)
                {
                    pixel[Alpha] = alpha;
                }

                break;
            }
        }
    }
}
