// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.JpegXr;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures JPEG XR DC-only encoding into a reusable writer.</summary>
public class JpegXrEncoderBenchmarks
{
    /// <summary>The width of the generated raster, including a partial macroblock.</summary>
    private const int Width = 513;

    /// <summary>The height of the generated raster, including a partial macroblock.</summary>
    private const int Height = 257;

    /// <summary>The green channel step between samples of the synthetic pattern.</summary>
    private const int GreenStep = 13;

    /// <summary>The blue channel step between samples of the synthetic pattern.</summary>
    private const int BlueStep = 7;

    /// <summary>The blue channel's byte offset within an RGBA pixel.</summary>
    private const int BlueOffset = 2;

    /// <summary>The source size in pixels.</summary>
    private static readonly ImageSize Size = new(Width, Height);

    /// <summary>The generated source pixels reused across benchmark invocations.</summary>
    private byte[] _pixels = [];

    /// <summary>The destination with enough initial capacity for the reserved JPEG XR buffer.</summary>
    private ArrayBufferWriter<byte> _destination = new();

    /// <summary>Creates a color raster with both coarse and fine variations before measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _pixels = new byte[Size.RedGreenBlueAlphaByteCount];
        _destination = new(Size.RedGreenBlueAlphaByteCount);
        for (var row = 0; row < Size.Height; row++)
        {
            for (var column = 0; column < Size.Width; column++)
            {
                var offset = ((row * Size.Width) + column) * ImageSize.PixelBytes;
                _pixels[offset] = (byte)(column + row);
                _pixels[offset + 1] = (byte)((column * GreenStep) - row);
                _pixels[offset + BlueOffset] = (byte)((row * BlueStep) - column);
                _pixels[offset + ImageSize.PixelBytes - 1] = byte.MaxValue;
            }
        }
    }

    /// <summary>Encodes the generated RGB image and commits exactly the written bytes.</summary>
    /// <returns>The number of encoded bytes.</returns>
    [Benchmark]
    public int EncodeJpegXrAverage()
    {
        _destination.ResetWrittenCount();
        JpegXrEncoder.Encode(_pixels, Size, _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }
}
