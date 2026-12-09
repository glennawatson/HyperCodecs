// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using HyperCodecs.Images;
using HyperCodecs.Images.Dcx;
using HyperCodecs.Images.Pcx;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures directory traversal and decoding a later page without reading earlier pixels.</summary>
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
public class DcxBenchmarks
{
    /// <summary>The index of the truecolour page.</summary>
    private const int TrueColourPage = 1;

    /// <summary>The independently encoded two-page input.</summary>
    private byte[] _source = [];

    /// <summary>The reused buffer for decoded RGBA pixels.</summary>
    private byte[] _pixels = [];

    /// <summary>The standalone PCX input used to measure the decode without the DCX directory lookup.</summary>
    private ReadOnlyMemory<byte> _page;

    /// <summary>Loads the encoded container and sizes its output buffer.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _source = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-dcx-pages.dcx"));
        _pixels = new byte[DcxImages.GetSize(_source, TrueColourPage, CancellationToken.None).RedGreenBlueAlphaByteCount];
        var entries = DcxPageTable.Read(_source, CancellationToken.None);
        var pageRange = DcxPageTable.GetPage(entries, _source.Length, TrueColourPage);
        _page = _source.AsMemory()[pageRange];
    }

    /// <summary>Measures the directory walk without decoding any pages.</summary>
    /// <returns>The validated page count.</returns>
    [Benchmark]
    [BenchmarkCategory("Directory")]
    public int CountDcxPages() => DcxImages.GetPageCount(_source, CancellationToken.None);

    /// <summary>Measures standalone PCX decoding as the baseline for container overhead.</summary>
    /// <returns>The decoded page size.</returns>
    [Benchmark(Baseline = true)]
    [BenchmarkCategory("Decode")]
    public ImageSize DecodeStandalonePcxPage() => PcxImage.Decode(_page.Span, _pixels, CancellationToken.None);

    /// <summary>Measures a complete decode of the second page into the reused buffer.</summary>
    /// <returns>The decoded page size.</returns>
    [Benchmark]
    [BenchmarkCategory("Decode")]
    public ImageSize DecodeSecondDcxPage() => DcxImages.Decode(_source, TrueColourPage, _pixels, CancellationToken.None);
}
