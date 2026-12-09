// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Compares TIFF-FX validation and decode with the same TIFF decode without fax profile checks.</summary>
public class HyperCodecsTiffFaxBenchmarks
{
    /// <summary>The RFC 3949 minimal-profile fixture.</summary>
    private const string ProfileS = "image-tiff-fx-s.tif";

    /// <summary>The RFC 3949 extended-profile fixture.</summary>
    private const string ProfileF = "image-tiff-fx-f.tif";

    /// <summary>The reusable seekable input used to measure segment streaming.</summary>
    private readonly MemoryStream _stream = new();

    /// <summary>The input file reused for both measurements.</summary>
    private byte[] _encoded = [];

    /// <summary>The destination reused for both measurements.</summary>
    private byte[] _pixels = [];

    /// <summary>The packed destination reused by bilevel decoding.</summary>
    private byte[] _packed = [];

    /// <summary>Gets or sets the fixture used for the baseline and validated decode.</summary>
    [Params(ProfileS, ProfileF)]
    public string FileName { get; set; } = ProfileS;

    /// <summary>Resolves the dimensions and allocates the caller-owned destination.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _encoded = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", FileName));
        _stream.Write(_encoded);
        var size = TiffFaxImages.GetSize(_encoded, 0, CancellationToken.None);
        _pixels = new byte[size.RedGreenBlueAlphaByteCount];
        _packed = new byte[size.BilevelByteCount];
    }

    /// <summary>Releases the benchmark's input stream.</summary>
    [GlobalCleanup]
    public void Cleanup() => _stream.Dispose();

    /// <summary>Decodes using the ordinary TIFF page reader.</summary>
    /// <returns>The first decoded red sample.</returns>
    [Benchmark(Baseline = true)]
    public byte DecodeTiff()
    {
        _ = TiffImages.Decode(_encoded, 0, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Validates the fax profile before decoding with the same page reader.</summary>
    /// <returns>The first decoded red sample.</returns>
    [Benchmark]
    public byte DecodeTiffFax()
    {
        _ = TiffFaxImages.Decode(_encoded, 0, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Decodes the fax TIFF directly to packed rows.</summary>
    /// <returns>The first output byte.</returns>
    [Benchmark]
    public byte DecodeBilevel()
    {
        _ = TiffImages.DecodeBilevel(_encoded, 0, _packed, CancellationToken.None);
        return _packed[0];
    }

    /// <summary>Decodes packed rows using bounded reads from a seekable TIFF stream.</summary>
    /// <returns>The decoded page dimensions.</returns>
    [Benchmark]
    public ValueTask<ImageSize> DecodeStreamBilevel()
    {
        _stream.Position = 0;
        return TiffStreams.DecodeBilevelAsync(_stream, _packed, CancellationToken.None);
    }
}
