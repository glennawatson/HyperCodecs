// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Decodes the PNG and DIB representations in a mixed Windows icon file.</summary>
public class IcoImagesBenchmarks
{
    /// <summary>The reusable input containing both representations.</summary>
    private byte[] _source = [];

    /// <summary>The reusable destination sized for the largest representation.</summary>
    private byte[] _destination = [];

    /// <summary>Loads an independently encoded icon that contains several image entries.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _source = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-mixed.ico"));
        _destination = new byte[ImageDecoders.GetSize(_source, CancellationToken.None).RedGreenBlueAlphaByteCount];
    }

    /// <summary>Decodes a monochrome DIB with a legacy opacity mask.</summary>
    /// <returns>The first decoded red sample.</returns>
    [Benchmark]
    public byte DecodeMaskedDib()
    {
        _ = IcoImages.Decode(_source, 0, _destination, CancellationToken.None);
        return _destination[0];
    }

    /// <summary>Decodes a native-alpha DIB representation by directory index.</summary>
    /// <returns>The first decoded red sample.</returns>
    [Benchmark]
    public byte DecodeAlphaDib()
    {
        _ = IcoImages.Decode(_source, 1, _destination, CancellationToken.None);
        return _destination[0];
    }

    /// <summary>Finds and decodes the largest representation, stored as a PNG.</summary>
    /// <returns>The first decoded red sample.</returns>
    [Benchmark]
    public byte DecodePng()
    {
        _ = ImageDecoders.Decode(_source, _destination, CancellationToken.None);
        return _destination[0];
    }
}
