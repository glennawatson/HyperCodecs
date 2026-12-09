// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Gif;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures animated GIF palette construction and LZW with caller-owned output.</summary>
public class GifAnimationEncoderBenchmarks
{
    /// <summary>The number of images written per animation.</summary>
    private const int Frames = 12;

    /// <summary>The number of columns grouped into each flat-colour tile.</summary>
    private const int Tile = 16;

    /// <summary>The output buffer, warmed to the animation size.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>The bounds of the GIF canvas.</summary>
    private ImageSize _size;

    /// <summary>The retained input rectangles.</summary>
    private GifAnimationFrame[] _frames = [];

    /// <summary>Gets or sets the canvas width, exercising small stacks and larger dictionary rentals.</summary>
    [Params(15, 129)]
    public int Side { get; set; }

    /// <summary>Gets or sets whether to use independent palette indices rather than flat tiled sprites.</summary>
    [Params(false, true)]
    public bool Noise { get; set; }

    /// <summary>Builds deterministic frames and warms the reusable writer.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Delay = 40;
        _size = new(Side, Side);
        _frames = new GifAnimationFrame[Frames];
        for (var frame = 0; frame < _frames.Length; frame++)
        {
            _frames[frame] = new(CreatePixels(frame, Side, Noise), _size, TimeSpan.FromMilliseconds(Delay));
        }

        _ = Encode();
    }

    /// <summary>Writes a twelve-frame GIF animation and reuses the output memory.</summary>
    /// <returns>The number of encoded bytes.</returns>
    [Benchmark]
    public int Encode()
    {
        _output.ResetWrittenCount();
        GifAnimationEncoder.Encode(_frames, _size, 0, null, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Builds one exact-palette frame.</summary>
    /// <param name="frame">The frame index used to vary colours.</param>
    /// <param name="side">The size on each axis.</param>
    /// <param name="noise">Whether palette indices vary independently.</param>
    /// <returns>The packed RGBA pixels.</returns>
    private static byte[] CreatePixels(int frame, int side, bool noise)
    {
        const int GreenShift = 8;
        const uint Hash = 0x9E3779B1;
        const uint Colours = 0xFB;
        var pixels = new byte[new ImageSize(side, side).RedGreenBlueAlphaByteCount];
        for (var pixelIndex = 0; pixelIndex < side * side; pixelIndex++)
        {
            var cell = (uint)((pixelIndex / side / Tile) + (pixelIndex % side / Tile) + frame);
            var index = noise ? unchecked((uint)(pixelIndex + frame) * Hash) % Colours : cell;
            var colour = (0xFF000000 | (index << GreenShift) | index);
            BinaryPrimitives.WriteUInt32LittleEndian(pixels.AsSpan(pixelIndex * ImageSize.PixelBytes), colour);
        }

        return pixels;
    }
}
