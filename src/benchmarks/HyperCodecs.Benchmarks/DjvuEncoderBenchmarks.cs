// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Djvu;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures packing and Group 4 compression of bilevel DjVu pages.</summary>
public class DjvuEncoderBenchmarks
{
    /// <summary>A thumbnail with an incomplete last mask byte.</summary>
    private const int ThumbnailWidth = 63;

    /// <summary>The width of an aligned document preview.</summary>
    private const int PreviewWidth = 512;

    /// <summary>The width of an unaligned large page.</summary>
    private const int PageWidth = 2049;

    /// <summary>The width divided by the height.</summary>
    private const int AspectRatio = 2;

    /// <summary>One side of the black and white rectangles in the page.</summary>
    private const int TileSize = 16;

    /// <summary>The reused encoded output.</summary>
    private readonly ArrayBufferWriter<byte> _destination = new();

    /// <summary>The reusable source RGBA8 pixels.</summary>
    private byte[] _pixels = [];

    /// <summary>The dimensions for the current input.</summary>
    private ImageSize _size;

    /// <summary>Gets or sets the width of the source page.</summary>
    [Params(ThumbnailWidth, PreviewWidth, PageWidth)]
    public int Width { get; set; }

    /// <summary>Initializes the input and grows the destination before measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _size = new(Width, Width / AspectRatio);
        _pixels = new byte[_size.RedGreenBlueAlphaByteCount];
        for (var row = 0; row < _size.Height; row++)
        {
            FillRow(_pixels.AsSpan(row * Width * ImageSize.PixelBytes, Width * ImageSize.PixelBytes), row);
        }

        DjvuEncoder.Encode(_pixels, _size, _destination, CancellationToken.None);
    }

    /// <summary>Encodes one page to the reused destination.</summary>
    /// <returns>The complete file length.</returns>
    [Benchmark]
    public int EncodePage()
    {
        _destination.ResetWrittenCount();
        DjvuEncoder.Encode(_pixels, _size, _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }

    /// <summary>Builds a row of opaque pixels with regular white and black transitions.</summary>
    /// <param name="pixels">The row's RGBA storage.</param>
    /// <param name="row">The row index in the tile pattern.</param>
    private static void FillRow(Span<byte> pixels, int row)
    {
        for (var column = 0; column < pixels.Length / ImageSize.PixelBytes; column++)
        {
            var pixel = pixels.Slice(column * ImageSize.PixelBytes, ImageSize.PixelBytes);
            pixel.Fill((((column / TileSize) + (row / TileSize)) & 1) != 0 ? byte.MaxValue : (byte)0);
            pixel[^1] = byte.MaxValue;
        }
    }
}
