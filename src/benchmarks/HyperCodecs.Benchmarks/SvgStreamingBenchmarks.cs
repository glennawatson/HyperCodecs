// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures XML that is discarded rather than retained by the SVG painter.</summary>
public class SvgStreamingBenchmarks
{
    /// <summary>The small document's number of descriptive elements.</summary>
    private const int FewElements = 32;

    /// <summary>The large document's number of descriptive elements.</summary>
    private const int ManyElements = 32_768;

    /// <summary>The output viewport, independent of the input's XML size.</summary>
    private static readonly ImageSize Size = new(1, 1);

    /// <summary>The reused output pixel.</summary>
    private readonly byte[] _pixels = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>The generated SVG source.</summary>
    private ReadOnlyMemory<byte> _source;

    /// <summary>Gets or sets the number of descriptive nodes preceding the image.</summary>
    [Params(FewElements, ManyElements)]
    public int Elements { get; set; }

    /// <summary>Builds the document outside measured iterations.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var writer = new ArrayBufferWriter<byte>();
        writer.Write("""<svg xmlns="http://www.w3.org/2000/svg">"""u8);
        for (var element = 0; element < Elements; element++)
        {
            writer.Write("<desc>descriptive markup</desc>"u8);
        }

        writer.Write("""<rect width="1" height="1" fill="#246"/></svg>"""u8);
        _source = writer.WrittenMemory;
    }

    /// <summary>Renders the document through the public entry point.</summary>
    /// <returns>The first rendered colour channel.</returns>
    [Benchmark]
    public byte Render()
    {
        SvgRenderer.Render(_source, Size, _pixels, CancellationToken.None);
        return _pixels[0];
    }
}
