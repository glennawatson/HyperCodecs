// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures end-to-end native row delivery for single-tile grayscale PDF-like images.</summary>
public class Jpeg2000CompressedRowBenchmarks
{
    /// <summary>The large, zero-coefficient page.</summary>
    private byte[] _empty = [];

    /// <summary>The smaller patterned multi-quality-layer page.</summary>
    private byte[] _detailed = [];

    /// <summary>Builds the two compressed inputs before measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int PageWidth = 1816;
        const int PageHeight = 2983;
        const int TextureWidth = 483;
        const int TextureHeight = 637;
        const int EmptyLevels = 5;
        const int DetailedLevels = 3;
        const ushort Layers = 2;
        var page = new ImageSize(PageWidth, PageHeight);
        var detailed = new ImageSize(TextureWidth, TextureHeight);
        _empty = Encode(new(EmptyLevels, page, default, 1, 0), false);
        _detailed = Encode(new(DetailedLevels, detailed, default, Layers, 0) { Progression = Jpeg2000Progression.ResolutionLayerComponentPosition }, true);
    }

    /// <summary>Decodes the large page whose packets have no coefficients.</summary>
    /// <returns>The number of delivered samples.</returns>
    [Benchmark]
    public int DecodeEmptyPage() => Count(_empty);

    /// <summary>Indexes and decodes the patterned page without allocating a whole sample plane.</summary>
    /// <returns>The number of delivered samples.</returns>
    [Benchmark]
    public int DecodeDetailedPage() => Count(_detailed);

    /// <summary>Encodes one grayscale component in one tile.</summary>
    /// <param name="options">The coding parameters, including the full page dimensions as tile size.</param>
    /// <param name="patterned">Whether to include a synthetic document-like pattern.</param>
    /// <returns>The complete compressed codestream.</returns>
    private static byte[] Encode(in Jpeg2000EncodingOptions options, bool patterned)
    {
        const int Midpoint = 128;
        var size = options.TileSize;
        var samples = new int[size.Width * size.Height];
        if (patterned)
        {
            FillPattern(samples, size.Width);
        }
        else
        {
            samples.AsSpan().Fill(Midpoint);
        }

        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream(samples, size, [new(size, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false))], options, writer, CancellationToken.None);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Fills a light page with regular dark marks and a small repeated background variation.</summary>
    /// <param name="samples">The synthetic page samples.</param>
    /// <param name="width">The raster row width.</param>
    private static void FillPattern(Span<int> samples, int width)
    {
        const int LinePitch = 17;
        const int InkHeight = 11;
        const int CellPitch = 19;
        const int InkWidth = 8;
        const int Ink = 32;
        const int Paper = 248;
        const int Grain = 7;
        for (var index = 0; index < samples.Length; index++)
        {
            var y = Math.DivRem(index, width, out var x);
            samples[index] = x % CellPitch < InkWidth && y % LinePitch < InkHeight ? Ink : Paper - ((x + y) & Grain);
        }
    }

    /// <summary>Counts the reconstructed samples without retaining the borrowed rows.</summary>
    /// <param name="source">The complete JPEG 2000 codestream.</param>
    /// <returns>The delivered sample count.</returns>
    private static int Count(ReadOnlySpan<byte> source)
    {
        var samples = 0;
        _ = Jpeg2000Decoder.DecodePlanarRows(source, 0, CountRow, ref samples, CancellationToken.None);
        return samples;
    }

    /// <summary>Consumes one native row without copying it.</summary>
    /// <param name="row">The borrowed native row.</param>
    /// <param name="samples">The count of delivered samples.</param>
    /// <param name="token">Cancels row handling.</param>
    private static void CountRow(scoped Jpeg2000PlanarRow row, scoped ref int samples, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        samples += row.Samples.Length;
    }
}
