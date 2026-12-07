// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Dcx;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures DCX writing with existing PCX byte streams and a reused destination.</summary>
public class DcxEncoderBenchmarks
{
    /// <summary>The page count of a typical multi-page input.</summary>
    private const int DocumentPageCount = 32;

    /// <summary>The reusable encoded output buffer.</summary>
    private ArrayBufferWriter<byte> _output = new();

    /// <summary>The input PCX page views in output order.</summary>
    private ReadOnlyMemory<byte>[] _pages = [];

    /// <summary>Gets or sets the number of pages to write.</summary>
    [Params(1, DocumentPageCount, DcxPageTable.MaximumEntries)]
    public int PageCount { get; set; }

    /// <summary>Loads indexed and truecolour PCX pages and reserves the output capacity.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var source = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-dcx-pages.dcx")).AsMemory();
        var directory = DcxPageTable.Read(source.Span, CancellationToken.None);
        var sourcePageCount = directory.Length / sizeof(uint);
        var outputLength = DcxPageTable.MaximumHeaderBytes;
        _pages = new ReadOnlyMemory<byte>[PageCount];
        for (var index = 0; index < _pages.Length; index++)
        {
            var range = DcxPageTable.GetPage(directory, source.Length, index % sourcePageCount);
            var page = source[range];
            _pages[index] = page;
            outputLength += page.Length;
        }

        _output = new(outputLength);
    }

    /// <summary>Writes the validated PCX pages and their DCX offsets to the reused buffer.</summary>
    /// <returns>The number of encoded bytes.</returns>
    [Benchmark]
    public int Encode()
    {
        _output.ResetWrittenCount();
        DcxImages.Encode(_pages, _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
