// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Compares the two BigTIFF entry points on the same encoded files and reused output buffer.</summary>
public class HyperCodecsBigTiffBenchmarks
{
    /// <summary>The encoded first page and its directory chain.</summary>
    private byte[] _source = [];

    /// <summary>The reusable output buffer.</summary>
    private byte[] _pixels = [];

    /// <summary>The seekable view over the same encoded bytes.</summary>
    private MemoryStream? _stream;

    /// <summary>Gets or sets the independently encoded file under test.</summary>
    [Params("image-bigtiff-le.tif", "image-bigtiff-be.tif")]
    public string FileName { get; set; } = string.Empty;

    /// <summary>Loads the selected fixture and sizes the caller's output buffer.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _source = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", FileName));
        _stream = new(_source, writable: false);
        _pixels = new byte[ImageDecoders.GetSize(_source, CancellationToken.None).RedGreenBlueAlphaByteCount];
    }

    /// <summary>Closes the input view.</summary>
    [GlobalCleanup]
    public void Cleanup() => _stream?.Dispose();

    /// <summary>Decodes the first page from a contiguous input.</summary>
    /// <returns>The first page dimensions.</returns>
    [Benchmark(Baseline = true)]
    public ImageSize DecodeMemory() => ImageDecoders.Decode(_source, _pixels, CancellationToken.None);

    /// <summary>Decodes the first page through a seekable input.</summary>
    /// <returns>The first page dimensions.</returns>
    [Benchmark]
    public ValueTask<ImageSize> DecodeSeekable()
    {
        var source = Required.Value(_stream);
        source.Position = 0;
        return TiffStreams.DecodeAsync(source, _pixels, CancellationToken.None);
    }
}
