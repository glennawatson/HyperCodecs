// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures Windows cursor decoding with storage reused between operations.</summary>
public class CursorImagesBenchmarks
{
    /// <summary>The Windows cursor containing two DIB frames of different depths.</summary>
    private byte[] _dib = [];

    /// <summary>The Windows cursor containing a PNG frame.</summary>
    private byte[] _png = [];

    /// <summary>The packed RGBA8 output, sized for the largest fixture.</summary>
    private byte[] _pixels = [];

    /// <summary>Loads the encoded frames and prepares the output outside the measured region.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        _dib = File.ReadAllBytes(Path.Combine(fixtures, "image-frames.cur"));
        _png = File.ReadAllBytes(Path.Combine(fixtures, "image-png.cur"));
        _pixels = new byte[ImageDecoders.GetSize(_png, CancellationToken.None).RedGreenBlueAlphaByteCount];
    }

    /// <summary>Decodes the indexed DIB frame and its one-bit opacity mask.</summary>
    /// <returns>The decoded frame and its hotspot.</returns>
    [Benchmark]
    public CursorFrame DecodeIndexed() => CursorImages.Decode(_dib, 0, _pixels, CancellationToken.None);

    /// <summary>Decodes the DIB frame with an eight-bit alpha channel.</summary>
    /// <returns>The decoded frame and its hotspot.</returns>
    [Benchmark]
    public CursorFrame DecodeBlueGreenRedAlpha() => CursorImages.Decode(_dib, 1, _pixels, CancellationToken.None);

    /// <summary>Decodes the PNG-compressed frame.</summary>
    /// <returns>The decoded frame and its hotspot.</returns>
    [Benchmark]
    public CursorFrame DecodePng() => CursorImages.Decode(_png, 0, _pixels, CancellationToken.None);
}
