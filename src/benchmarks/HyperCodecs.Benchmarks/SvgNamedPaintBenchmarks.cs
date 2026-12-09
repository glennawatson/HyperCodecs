// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures presentation attributes and inline CSS containing named paints.</summary>
public class SvgNamedPaintBenchmarks
{
    /// <summary>The number of shape groups in the document.</summary>
    private const int Groups = 256;

    /// <summary>The output viewport.</summary>
    private static readonly ImageSize Size = new(1, 1);

    /// <summary>The reused output pixel.</summary>
    private readonly byte[] _pixels = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>The generated SVG document.</summary>
    private ReadOnlyMemory<byte> _source;

    /// <summary>The generated SVG document with unresolved local paint servers.</summary>
    private ReadOnlyMemory<byte> _fallbacks;

    /// <summary>Builds the document outside measured iterations.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var writer = new ArrayBufferWriter<byte>();
        writer.Write("""<svg xmlns="http://www.w3.org/2000/svg">"""u8);
        for (var group = 0; group < Groups; group++)
        {
            writer.Write("""
                <g color="LightGoldenRodYellow">
                  <rect width="1" height="1" fill="red"/>
                  <rect width="1" height="1" style="fill:DARKSLATEGRAY;stroke:skyblue;stroke-width:0"/>
                  <rect width="1" height="1" fill="currentColor"/>
                </g>
                """u8);
        }

        writer.Write("</svg>"u8);
        _source = writer.WrittenMemory;

        var fallbacks = new ArrayBufferWriter<byte>();
        fallbacks.Write("""<svg xmlns="http://www.w3.org/2000/svg">"""u8);
        for (var group = 0; group < Groups; group++)
        {
            fallbacks.Write("""
                <rect width="1" height="1" fill="url(#missing) red"/>
                <rect width="1" height="1" style="fill:url('#missing') blue"/>
                """u8);
        }

        fallbacks.Write("</svg>"u8);
        _fallbacks = fallbacks.WrittenMemory;
    }

    /// <summary>Renders the named paints through the normal entry point.</summary>
    /// <returns>The rendered red channel.</returns>
    [Benchmark]
    public byte RenderNamedPaints()
    {
        SvgRenderer.Render(_source, Size, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Reads local references in both attributes and inline CSS, then renders their fallback colours.</summary>
    /// <returns>The rendered blue channel.</returns>
    [Benchmark]
    public byte RenderPaintServerFallbacks()
    {
        const int BlueChannel = 2;
        SvgRenderer.Render(_fallbacks, Size, _pixels, CancellationToken.None);
        return _pixels[BlueChannel];
    }
}
