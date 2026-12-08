// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Gif;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures direct GIF import to reusable RGB or BGRA output.</summary>
public class GifFirstImageBenchmarks
{
    /// <summary>The offset of the logical screen dimensions after the GIF signature and version.</summary>
    private const int ScreenSizeOffset = 6;

    /// <summary>The divisor used to clip the frame to half its width and height.</summary>
    private const int Half = 2;

    /// <summary>The 257 by 193 opaque GIF.</summary>
    private byte[] _opaque = [];

    /// <summary>An opaque GIF whose declared screen is smaller than the image rectangle.</summary>
    private byte[] _clipped = [];

    /// <summary>The 19 by 23 interlaced GIF with a transparent index.</summary>
    private byte[] _transparent = [];

    /// <summary>The reusable byte buffer large enough for either image.</summary>
    private byte[] _destination = [];

    /// <summary>Loads the pinned GIF fixtures and allocates the output outside the measured operations.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        _opaque = File.ReadAllBytes(Path.Combine(folder, "image-gif-benchmark.gif"));
        _transparent = File.ReadAllBytes(Path.Combine(folder, "image-gif89a.gif"));
        var size = GifImages.OpenFirstImage(_opaque, CancellationToken.None).Size;
        _destination = new byte[size.RedGreenBlueAlphaByteCount];
        _clipped = _opaque.ToArray();
        BinaryPrimitives.WriteUInt16LittleEndian(_clipped.AsSpan(ScreenSizeOffset), (ushort)(size.Width / Half));
        BinaryPrimitives.WriteUInt16LittleEndian(_clipped.AsSpan(ScreenSizeOffset + sizeof(ushort)), (ushort)(size.Height / Half));
    }

    /// <summary>Writes the first opaque GIF image directly to three-byte RGB pixels.</summary>
    [Benchmark]
    public void DecodeOpaqueRedGreenBlue24() =>
        GifImages.OpenFirstImage(_opaque, CancellationToken.None).DecodeRedGreenBlue24(_destination, CancellationToken.None);

    /// <summary>Writes the first opaque GIF image directly to BGRA pixels.</summary>
    [Benchmark]
    public void DecodeOpaqueBlueGreenRedAlpha32() =>
        GifImages.OpenFirstImage(_opaque, CancellationToken.None).DecodeBlueGreenRedAlpha32(_destination, CancellationToken.None);

    /// <summary>Writes a transparent interlaced first image directly to BGRA pixels.</summary>
    [Benchmark]
    public void DecodeTransparentBlueGreenRedAlpha32() =>
        GifImages.OpenFirstImage(_transparent, CancellationToken.None).DecodeBlueGreenRedAlpha32(_destination, CancellationToken.None);

    /// <summary>Writes the visible portion of an oversized opaque frame directly to RGB24.</summary>
    [Benchmark]
    public void DecodePdfClippedRedGreenBlue24() =>
        GifImages.OpenFirstImage(_clipped, GifFirstImageReadMode.PdfCompatible, CancellationToken.None).DecodeRedGreenBlue24(_destination, CancellationToken.None);

    /// <summary>Writes an interlaced image through the PDF import path.</summary>
    [Benchmark]
    public void DecodePdfTransparentBlueGreenRedAlpha32() =>
        GifImages.OpenFirstImage(_transparent, GifFirstImageReadMode.PdfCompatible, CancellationToken.None).DecodeBlueGreenRedAlpha32(_destination, CancellationToken.None);
}
