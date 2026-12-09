// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Writes TIFF metadata and JPEG APP1 framing into a reused buffer.</summary>
public class HyperCodecsExifWriterBenchmarks
{
    /// <summary>The reusable destination.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>The loaded Exif block with a JPEG thumbnail.</summary>
    private ExifMetadata _metadata;

    /// <summary>Loads the existing Exif fixture and reserves room to append its segment.</summary>
    /// <exception cref="InvalidDataException">The fixture contains no Exif metadata.</exception>
    [GlobalSetup]
    public void Setup()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-exif-metadata.jpg");
        var source = File.ReadAllBytes(path);
        if (!ExifMetadataReader.TryReadJpeg(source, CancellationToken.None, out _metadata))
        {
            throw new InvalidDataException("The JPEG fixture contains no Exif metadata.");
        }

        _ = _output.GetSpan(source.Length);
    }

    /// <summary>Appends the TIFF block without changing its contents.</summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int WriteTiff()
    {
        _output.ResetWrittenCount();
        ExifMetadataWriter.WriteTiff(in _metadata, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Validates and frames the block as a JPEG APP1 segment.</summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int WriteJpegApp1()
    {
        _output.ResetWrittenCount();
        ExifMetadataWriter.WriteJpegApplication1(in _metadata, _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
