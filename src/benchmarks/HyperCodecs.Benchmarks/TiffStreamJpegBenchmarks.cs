// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Images.Tiff;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures seekable TIFF JPEG decoding with bounded segment storage.</summary>
public class TiffStreamJpegBenchmarks
{
    /// <summary>The odd page size used to exercise short strips and clipped edge tiles.</summary>
    private static readonly ImageSize Size = new(513, 257);

    /// <summary>The pixel buffer reused by every decode.</summary>
    private readonly byte[] _output = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>The seekable file reset before each decode.</summary>
    private MemoryStream? _stream;

    /// <summary>Gets or sets whether to read interleaved tiled JPEG rather than abbreviated strips.</summary>
    [Params(false, true)]
    public bool Tiled { get; set; }

    /// <summary>Builds the sample file outside the measured path.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int TileSide = 64;
        const int Quality = 90;
        const int Seed = 971;
        var segment = Tiled ? new ImageSize(TileSide, TileSide) : Size;
        var pixels = new byte[segment.RedGreenBlueAlphaByteCount];
        new SeededRandom(Seed).NextBytes(pixels);
        var encoded = new ArrayBufferWriter<byte>();
        if (Tiled)
        {
            JpegEncoder.Encode(pixels, segment, Quality, JpegChromaSubsampling.Yuv444, encoded, CancellationToken.None);
            var tiles = (((Size.Width - 1) / TileSide) + 1) * (((Size.Height - 1) / TileSide) + 1);
            var segments = Enumerable.Repeat(encoded.WrittenSpan.ToArray(), tiles).ToArray();
            _stream = new(TiffJpegFixtures.Wrap(Size, TileSide, TiffPhotometric.LumaChroma, true, segments, []), writable: false);
            return;
        }

        TiffImages.EncodeJpeg(pixels, Size, encoded, Quality, JpegChromaSubsampling.Yuv420, CancellationToken.None);
        _stream = new(encoded.WrittenSpan.ToArray(), writable: false);
    }

    /// <summary>Releases the reused stream.</summary>
    [GlobalCleanup]
    public void Cleanup() => _stream?.Dispose();

    /// <summary>Decodes the JPEG segments directly from the seekable stream.</summary>
    /// <returns>The pending decode and expected page dimensions.</returns>
    [Benchmark]
    public ValueTask<ImageSize> DecodeSeekable()
    {
        var stream = Required.Value(_stream);
        stream.Position = 0;
        return TiffStreams.DecodeAsync(stream, _output, CancellationToken.None);
    }
}
