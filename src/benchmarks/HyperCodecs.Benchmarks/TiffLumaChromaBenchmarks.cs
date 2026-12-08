// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures non-JPEG TIFF luma-chroma with the caller's reused pixel buffer.</summary>
public class TiffLumaChromaBenchmarks
{
    /// <summary>The in-memory TIFF.</summary>
    private byte[] _file = [];

    /// <summary>The resettable seekable view of the encoded file.</summary>
    private MemoryStream? _stream;

    /// <summary>The destination reused on every call.</summary>
    private byte[] _pixels = [];

    /// <summary>Gets or sets the chroma spacing on both axes.</summary>
    [Params(1, 2)]
    public int Sampling { get; set; }

    /// <summary>Gets or sets whether the input uses Deflate compression.</summary>
    [Params(false, true)]
    public bool Deflate { get; set; }

    /// <summary>Prepares the file and warms the decode path.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Width = 256;
        const int Height = 128;
        const int RowsPerStrip = 32;
        const int ChromaComponents = 2;
        const int LumaOffset = 16;
        const int LumaCodes = 220;
        const int ChromaOffset = 96;
        const int ChromaCodes = 65;
        var size = new ImageSize(Width, Height);
        var chroma = new ImageSize(Sampling, Sampling);
        var lumas = Sampling * Sampling;
        var units = Width * RowsPerStrip / lumas;
        var unit = lumas + ChromaComponents;
        var strip = new byte[units * unit];
        for (var offset = 0; offset < strip.Length; offset += unit)
        {
            var luma = (byte)(LumaOffset + (offset % LumaCodes));
            strip.AsSpan(offset, lumas).Fill(luma);
            strip[offset + lumas] = (byte)(ChromaOffset + (offset % ChromaCodes));
            strip[offset + lumas + 1] = (byte)(ChromaOffset + ((offset / unit) % ChromaCodes));
        }

        _pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var strips = Enumerable.Repeat(strip, Height / RowsPerStrip).ToArray();
        _file = TiffLumaChromaFixture.Create(new(size, chroma, RowsPerStrip, false, false, 1, Deflate), strips, false);
        _stream = new(_file, writable: false);
        _ = Decode();
    }

    /// <summary>Releases the stream that is reused across decode operations.</summary>
    [GlobalCleanup]
    public void Cleanup() => _stream?.Dispose();

    /// <summary>Decodes an entire page into the reused destination.</summary>
    /// <returns>The dimensions reported by the decoder.</returns>
    [Benchmark]
    public ImageSize Decode() => ImageDecoders.Decode(_file, _pixels, CancellationToken.None);

    /// <summary>Seeks through independent strips and writes into the reused raster.</summary>
    /// <returns>The pending seekable decode.</returns>
    [Benchmark]
    public ValueTask<ImageSize> DecodeSeekable()
    {
        var stream = Required.Value(_stream);
        stream.Position = 0;
        return TiffStreams.DecodeAsync(stream, _pixels, CancellationToken.None);
    }
}
