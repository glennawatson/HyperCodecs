// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures streaming SVG style collection and matching of nested and instantiated graphics.</summary>
public class SvgStylesheetBenchmarks
{
    /// <summary>The number of nested or instantiated graphics in each fixture.</summary>
    private const int Groups = 128;

    /// <summary>The viewport kept small to focus the workload on CSS processing.</summary>
    private static readonly ImageSize Size = new(1, 1);

    /// <summary>The caller-owned output raster reused across iterations.</summary>
    private readonly byte[] _pixels = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>The document with child and descendant selectors.</summary>
    private ReadOnlyMemory<byte> _document;

    /// <summary>The stylesheet and graphics drawn through use references.</summary>
    private ReadOnlyMemory<byte> _references;

    /// <summary>Builds deterministic SVG inputs outside the measured iterations.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var writer = new ArrayBufferWriter<byte>();
        writer.Write("""<svg xmlns="http://www.w3.org/2000/svg">"""u8);
        writer.Write("""
            <style>
              rect { fill: black; }
              .outer > g.inner rect.ink { fill: lime !important; }
              g.inner .other { fill: red; }
            </style>
            """u8);
        for (var index = 0; index < Groups; index++)
        {
            writer.Write("""
                <g class="outer"><g class="inner"><g>
                  <rect class="ink other" width="1" height="1" style="fill:blue"/>
                </g></g></g>
                """u8);
        }

        writer.Write("</svg>"u8);
        _document = writer.WrittenMemory;

        var references = new ArrayBufferWriter<byte>();
        references.Write("""
            <svg xmlns="http://www.w3.org/2000/svg">
              <style>.ink { fill: lime; } defs .ink { fill: red; }</style>
              <defs><g id="sample"><rect class="ink" width="1" height="1"/></g></defs>
            """u8);
        for (var index = 0; index < Groups; index++)
        {
            references.Write("""<use href="#sample"/>"""u8);
        }

        references.Write("</svg>"u8);
        _references = references.WrittenMemory;
    }

    /// <summary>Renders local declarations that compete with presentation and inline values.</summary>
    /// <returns>The encoded red component of the output pixel.</returns>
    [Benchmark]
    public byte RenderNestedSelectors()
    {
        SvgRenderer.Render(_document, Size, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Renders repeated references with stylesheet matching scoped to each instance.</summary>
    /// <returns>The encoded red component of the output pixel.</returns>
    [Benchmark]
    public byte RenderInstanceSelectors()
    {
        SvgRenderer.Render(_references, Size, _pixels, CancellationToken.None);
        return _pixels[0];
    }
}
