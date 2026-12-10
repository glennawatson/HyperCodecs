// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures moving a 1080p image between straight and premultiplied alpha.</summary>
public class ImageFrameBenchmarks
{
    /// <summary>The image width.</summary>
    private const int Width = 1920;

    /// <summary>The image height.</summary>
    private const int Height = 1080;

    /// <summary>The straight pixels.</summary>
    private byte[] _straight = [];

    /// <summary>The straight output of the unpremultiply case.</summary>
    private byte[] _output = [];

    /// <summary>The premultiplied frame the unpremultiply case reads.</summary>
    private ImageFrame? _frame;

    /// <summary>Gets or sets the pixels converted.</summary>
    [Params(ImageFrameContent.Translucent, ImageFrameContent.Opaque)]
    public ImageFrameContent Content { get; set; }

    /// <summary>Prepares random straight pixels and their premultiplied frame.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 4_021;
        const int AlphaIndex = 3;
        const int PixelBytes = 4;
        _straight = new byte[new ImageSize(Width, Height).RedGreenBlueAlphaByteCount];
        new SeededRandom(Seed).NextBytes(_straight);
        if (Content == ImageFrameContent.Opaque)
        {
            for (var alpha = AlphaIndex; alpha < _straight.Length; alpha += PixelBytes)
            {
                _straight[alpha] = byte.MaxValue;
            }
        }

        _output = new byte[_straight.Length];
        _frame = ImageFrame.FromStraight(_straight, new(Width, Height), CancellationToken.None);
    }

    /// <summary>Returns the frame's pixels to the pool.</summary>
    [GlobalCleanup]
    public void Cleanup() => _frame?.Dispose();

    /// <summary>Creates a frame from straight pixels and returns it to the pool.</summary>
    /// <returns>The first premultiplied byte, so the work is observed.</returns>
    [Benchmark]
    public byte FromStraight()
    {
        using var frame = ImageFrame.FromStraight(_straight, new(Width, Height), CancellationToken.None);
        return frame.Pixels[0];
    }

    /// <summary>Converts straight pixels into a frame the caller already holds.</summary>
    /// <returns>The first premultiplied byte, so the work is observed.</returns>
    [Benchmark]
    public byte CopyFromStraight()
    {
        _frame!.CopyFromStraight(_straight, CancellationToken.None);
        return _frame.Pixels[0];
    }

    /// <summary>Writes a frame's pixels back as straight alpha.</summary>
    /// <returns>The first straight byte, so the work is observed.</returns>
    [Benchmark]
    public byte CopyStraightTo()
    {
        _frame!.CopyStraightTo(_output, CancellationToken.None);
        return _output[0];
    }
}
