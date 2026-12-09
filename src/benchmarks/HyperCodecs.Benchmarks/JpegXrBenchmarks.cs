// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures JPEG XR directory parsing and DC-band pixel decoding.</summary>
public class JpegXrBenchmarks
{
    /// <summary>The indexed frequency-order RGB input.</summary>
    private byte[] _source = [];

    /// <summary>The reusable RGB fixture's packed RGBA destination.</summary>
    private byte[] _destination = [];

    /// <summary>The spatial grayscale input.</summary>
    private byte[] _graySource = [];

    /// <summary>The reusable grayscale fixture's packed RGBA destination.</summary>
    private byte[] _grayDestination = [];

    /// <summary>Loads the spatial grayscale and frequency RGB fixtures with reusable output buffers.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var file = Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-jpeg-xr-color-dc.jxr");
        _source = File.ReadAllBytes(file);
        _destination = new byte[ImageDecoders.GetSize(_source, CancellationToken.None).RedGreenBlueAlphaByteCount];
        var gray = Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-jpeg-xr-gray-dc.jxr");
        _graySource = File.ReadAllBytes(gray);
        _grayDestination = new byte[ImageDecoders.GetSize(_graySource, CancellationToken.None).RedGreenBlueAlphaByteCount];
    }

    /// <summary>Measures the container and codestream header without pixel reconstruction.</summary>
    /// <returns>The display size.</returns>
    [Benchmark]
    public ImageSize GetJpegXrSize() => ImageDecoders.GetSize(_source, CancellationToken.None);

    /// <summary>Reconstructs the full RGBA raster into the reusable buffer.</summary>
    /// <returns>The display size.</returns>
    [Benchmark]
    public ImageSize DecodeJpegXrColorAverage() => ImageDecoders.Decode(_source, _destination, CancellationToken.None);

    /// <summary>Decodes macroblocks with rounding differences in the spatial grayscale fixture.</summary>
    /// <returns>The display size.</returns>
    [Benchmark]
    public ImageSize DecodeJpegXrGrayAverage() => ImageDecoders.Decode(_graySource, _grayDestination, CancellationToken.None);
}
