// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Benchmarks;

/// <summary>Encodes grayscale and indexed PNGs at every packed sample depth.</summary>
public class HyperCodecsPngPackedBenchmarks
{
    /// <summary>The number of visible pixels in each row.</summary>
    private const int Width = 1_921;

    /// <summary>The number of visible rows.</summary>
    private const int Height = 257;

    /// <summary>The number of source bytes between rows.</summary>
    private const int Stride = 1_934;

    /// <summary>The image dimensions.</summary>
    private static readonly ImageSize RasterSize = new(Width, Height);

    /// <summary>The reused destination.</summary>
    private readonly ArrayBufferWriter<byte> _destination = new();

    /// <summary>The source supplied as grayscale values or indices.</summary>
    private readonly byte[] _samples = new byte[Stride * Height];

    /// <summary>The packed straight RGBA palette.</summary>
    private byte[] _palette = [];

    /// <summary>Gets or sets the bit depth of grayscale values and palette indices.</summary>
    [ParamsAllValues]
    public PngGrayscaleDepth Depth { get; set; }

    /// <summary>Gets or sets whether to use Adam7.</summary>
    [Params(false, true)]
    public bool Interlaced { get; set; }

    /// <summary>Creates source samples and a palette sized for the chosen depth.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var entries = 1 << (1 << (int)Depth);
        var mask = entries - 1;
        for (var y = 0; y < Height; y++)
        {
            var row = _samples.AsSpan(y * Stride, Width);
            for (var x = 0; x < Width; x++)
            {
                row[x] = (byte)((x + y) & mask);
            }
        }

        const int Blue = ImageSize.PixelBytes - sizeof(ushort);
        const int Alpha = ImageSize.PixelBytes - 1;
        _palette = new byte[entries * ImageSize.PixelBytes];
        for (var index = 0; index < entries; index++)
        {
            var start = index * ImageSize.PixelBytes;
            _palette[start] = (byte)index;
            _palette[start + 1] = (byte)(byte.MaxValue - index);
            _palette[start + Blue] = (byte)(index ^ 0x55);
            _palette[start + Alpha] = index == 0 ? (byte)0 : byte.MaxValue;
        }
    }

    /// <summary>Writes a grayscale PNG at the selected bit depth.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodeGray()
    {
        _destination.ResetWrittenCount();
        PngEncoder.EncodeGrayscale(_samples, RasterSize, Stride, Depth, Interlaced, _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }

    /// <summary>Writes the same pixels as indices into a transparent palette.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodeIndexed()
    {
        _destination.ResetWrittenCount();
        PngEncoder.EncodeIndexed(_samples, RasterSize, Stride, _palette, Interlaced, _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }
}
