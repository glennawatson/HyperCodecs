// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.WindowsIcons;

namespace HyperCodecs.Benchmarks;

/// <summary>Writes packed BGRA scanlines and their opacity mask into reusable storage.</summary>
public class IcoEncoderBenchmarks
{
    /// <summary>A width with SIMD blocks, a scalar tail, and mask padding.</summary>
    private const int OddSide = 33;

    /// <summary>The seed for repeatable source colors.</summary>
    private const int PixelSeed = 0x49434F;

    /// <summary>The distance in pixels between transparent samples.</summary>
    private const int AlphaPeriod = 7;

    /// <summary>The dimensions for the active benchmark parameter.</summary>
    private ImageSize _size;

    /// <summary>The reused top-down RGBA8 input.</summary>
    private byte[] _pixels = [];

    /// <summary>The writer reused for each operation.</summary>
    private ArrayBufferWriter<byte> _output = new();

    /// <summary>Gets or sets both image dimensions in pixels.</summary>
    [Params(1, OddSide, WindowsIconDirectory.ExtendedDimension)]
    public int Side { get; set; }

    /// <summary>Creates the input pixels and reserves the exact output capacity.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _size = new(Side, Side);
        _pixels = new byte[_size.RedGreenBlueAlphaByteCount];
        new SeededRandom(PixelSeed).NextBytes(_pixels);
        const int alpha = ImageSize.PixelBytes - 1;
        for (var offset = alpha; offset < _pixels.Length; offset += AlphaPeriod * ImageSize.PixelBytes)
        {
            _pixels[offset] = 0;
        }

        _output = new(WindowsIconWriter.GetEncodedByteCount(_size, CancellationToken.None));
    }

    /// <summary>Writes a complete ICO file without allocating output storage.</summary>
    /// <returns>The number of encoded bytes.</returns>
    [Benchmark]
    public int EncodeIco()
    {
        _output.ResetWrittenCount();
        IcoEncoder.Encode(_pixels, _size, _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
