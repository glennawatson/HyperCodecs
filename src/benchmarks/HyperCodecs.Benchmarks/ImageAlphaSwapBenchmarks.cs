// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Benchmarks;

/// <summary>
/// Measures turning a 1080p straight RGBA frame into premultiplied BGRA three ways: the single vector pass, a vector premultiply followed
/// by a separate swap pass, and a scalar loop that does both a pixel at a time.
/// </summary>
public class ImageAlphaSwapBenchmarks
{
    /// <summary>The frame size.</summary>
    private static readonly ImageSize Size = new(1920, 1080);

    /// <summary>The straight source pixels.</summary>
    private byte[] _source = [];

    /// <summary>The destination.</summary>
    private byte[] _destination = [];

    /// <summary>Gets or sets whether every pixel is opaque, as in a photograph, or alpha varies, as in a cut-out.</summary>
    [Params(false, true)]
    public bool Opaque { get; set; }

    /// <summary>Prepares the source and destination.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 7_013;
        _source = Opaque ? BenchmarkPixels.Smooth(Size, Seed) : BenchmarkPixels.Premultiplied(Size, Seed);
        _destination = new byte[_source.Length];
    }

    /// <summary>Premultiplies and swaps in one vector pass.</summary>
    /// <returns>The first byte, so the work is observed.</returns>
    [Benchmark(Baseline = true)]
    public byte PremultiplySwapRedBlue()
    {
        ImageAlpha.PremultiplySwapRedBlue(_source, _destination);
        return _destination[0];
    }

    /// <summary>Premultiplies with vectors, then swaps red and blue in a second pass over the destination.</summary>
    /// <returns>The first byte, so the work is observed.</returns>
    [Benchmark]
    public byte PremultiplyThenSwap()
    {
        ImageAlpha.Premultiply(_source, _destination);
        foreach (ref var pixel in MemoryMarshal.Cast<byte, uint>(_destination.AsSpan()))
        {
            pixel = (pixel & 0xFF00FF00U) | ((pixel >> 16) & 0xFFU) | ((pixel & 0xFFU) << 16);
        }

        return _destination[0];
    }

    /// <summary>Premultiplies and swaps one pixel at a time, rounding the same way.</summary>
    /// <returns>The first byte, so the work is observed.</returns>
    [Benchmark]
    public byte ScalarLoop()
    {
        const int Third = 2;
        const int Alpha = 3;
        const int Pixel = 4;
        var source = _source.AsSpan();
        var destination = _destination.AsSpan();
        for (var at = 0; at < source.Length; at += Pixel)
        {
            var alpha = source[at + Alpha];
            var red = source[at];
            destination[at] = Scale(source[at + Third], alpha);
            destination[at + 1] = Scale(source[at + 1], alpha);
            destination[at + Third] = Scale(red, alpha);
            destination[at + Alpha] = alpha;
        }

        return _destination[0];
    }

    /// <summary>Multiplies a channel by alpha and divides by 255, rounding to nearest.</summary>
    /// <param name="channel">The channel.</param>
    /// <param name="alpha">The alpha.</param>
    /// <returns>The product.</returns>
    private static byte Scale(byte channel, byte alpha)
    {
        const int Bias = 128;
        const int Shift = 8;
        var product = (channel * alpha) + Bias;
        return (byte)((product + (product >> Shift)) >> Shift);
    }
}
