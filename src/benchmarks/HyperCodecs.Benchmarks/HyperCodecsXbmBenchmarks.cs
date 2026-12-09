// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures parsing and decoding X10 and X11 bitmaps with reused destination buffers.</summary>
public class HyperCodecsXbmBenchmarks
{
    /// <summary>The encoded X10 bitmap with word-padded rows.</summary>
    private byte[] _x10 = [];

    /// <summary>The encoded X11 bitmap.</summary>
    private byte[] _x11 = [];

    /// <summary>The destination for packed RGBA pixels.</summary>
    private byte[] _output = [];

    /// <summary>Loads monochrome images and allocates a shared destination.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        _x10 = File.ReadAllBytes(Path.Combine(directory, "image-x10.xbm"));
        _x11 = File.ReadAllBytes(Path.Combine(directory, "image-x11.xbm"));
        var size = XbmImages.GetInformation(_x11, CancellationToken.None).Size;
        _output = new byte[size.RedGreenBlueAlphaByteCount];
    }

    /// <summary>Parses the X11 declarations without decoding pixels.</summary>
    /// <returns>The bitmap dimensions and hotspot.</returns>
    [Benchmark]
    public XbmImageInformation ReadX11Header() => XbmImages.GetInformation(_x11, CancellationToken.None);

    /// <summary>Decodes the X10 word initializer.</summary>
    /// <returns>The bitmap dimensions and hotspot.</returns>
    [Benchmark]
    public XbmImageInformation DecodeX10() => XbmImages.Decode(_x10, _output, CancellationToken.None);

    /// <summary>Decodes the X11 byte initializer.</summary>
    /// <returns>The bitmap dimensions and hotspot.</returns>
    [Benchmark]
    public XbmImageInformation DecodeX11() => XbmImages.Decode(_x11, _output, CancellationToken.None);
}
