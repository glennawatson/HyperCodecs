// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures PLIO masks with long runs or rapidly changing 24-bit labels.</summary>
public class FitsPlioImageBenchmarks
{
    /// <summary>The mask width.</summary>
    private const int Width = 257;

    /// <summary>The mask height.</summary>
    private const int Height = 129;

    /// <summary>The cycling mask label bound.</summary>
    private const int MaximumLabel = 0xFF_FFFF;

    /// <summary>A multiplier that changes successive dense labels.</summary>
    private const int Step = 0x91_3517;

    /// <summary>The native mask input.</summary>
    private readonly int[] _labels = new int[Width * Height];

    /// <summary>The reusable decoded mask.</summary>
    private readonly int[] _decoded = new int[Width * Height];

    /// <summary>The reusable grayscale preview output.</summary>
    private readonly byte[] _redGreenBlueAlpha = new byte[Width * Height * ImageSize.PixelBytes];

    /// <summary>The reusable FITS file writer.</summary>
    private readonly ArrayBufferWriter<byte> _writer = new();

    /// <summary>The encoded mask for decode benchmarks.</summary>
    private byte[] _file = [];

    /// <summary>Gets or sets whether most pixels are zero.</summary>
    [Params(true, false)]
    public bool Sparse { get; set; }

    /// <summary>Generates a mask for the current workload and warms the writer.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int RegionWidth = 11;
        const int RegionPeriod = 16;
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var index = (y * Width) + x;
                var regionLabel = x < RegionWidth && y % RegionPeriod == 0 ? y + 1 : 0;
                _labels[index] = Sparse ? regionLabel : (index * Step) & MaximumLabel;
            }
        }

        EncodeTiles();
        _file = _writer.WrittenSpan.ToArray();
    }

    /// <summary>Writes the mask to a reused output buffer.</summary>
    [Benchmark]
    public void EncodeTiles()
    {
        _writer.ResetWrittenCount();
        FitsImages.EncodeTiledSamples(_labels, [Width, Height], FitsScaling.Identity, FitsTileCompression.Plio, _writer, CancellationToken.None);
    }

    /// <summary>Expands the native label plane.</summary>
    /// <returns>The mask geometry and storage type.</returns>
    [Benchmark]
    public FitsImageInformation ReadNativeTiles() => FitsImages.ReadRaw(_file, _decoded, CancellationToken.None);

    /// <summary>Expands and projects the mask into a grayscale preview.</summary>
    /// <returns>The preview dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeTilePreview() => FitsImages.Decode(_file, _redGreenBlueAlpha, CancellationToken.None);
}
