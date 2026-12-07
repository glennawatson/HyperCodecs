// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Reads orientation and a JPEG thumbnail directly from an Exif APP1 segment.</summary>
public class HyperCodecsExifBenchmarks
{
    /// <summary>The JPEG containing Exif metadata.</summary>
    private byte[] _jpeg = [];

    /// <summary>Loads a JPEG with all five Exif directories.</summary>
    [GlobalSetup]
    public void Setup() =>
        _jpeg = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-exif-metadata.jpg"));

    /// <summary>Reads Exif metadata without decoding the primary image or thumbnail.</summary>
    /// <returns>The size of the JPEG thumbnail.</returns>
    [Benchmark]
    public int ReadJpegMetadata() =>
        ExifMetadataReader.TryReadJpeg(_jpeg, CancellationToken.None, out var metadata) ? metadata.JpegThumbnail.Length : 0;
}
