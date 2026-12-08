// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures dashed and dotted SVG outlines without allocating a result raster.</summary>
public class SvgDashBenchmarks
{
    /// <summary>The output size of the prepared synthetic documents.</summary>
    private static readonly ImageSize Size = new(512, 256);

    /// <summary>Horizontal dashed strokes with inherited styles and calibrated lengths.</summary>
    private static readonly byte[] Lines = """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 256">
          <g fill="none" stroke="#225599" stroke-width="8" stroke-dasharray="14 9" stroke-dashoffset="-2">
            <path d="M4 24 H508 M4 52 H508 M4 72 H508 M4 100 H508 M4 128 H508 M4 156 H508 M4 184 H508 M4 212 H508"/>
            <path d="M4 240 H508" pathLength="252"/>
          </g>
        </svg>
        """u8.ToArray();

    /// <summary>A closed curved outline that needs more than the inline edge scratch.</summary>
    private static readonly byte[] RoundedRectangle = """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 256">
          <rect x="11" y="11" width="480" height="229" rx="24" ry="32" transform="skewX(4)"
                fill="#202020" stroke="#abc" stroke-linejoin="round" stroke-linecap="round"
                stroke-width="5" stroke-dasharray="12, 4, 2" stroke-dashoffset="-3pt"/>
        </svg>
        """u8.ToArray();

    /// <summary>A visible run of tiny, overlapping round dots on a very long off-screen path.</summary>
    private static readonly byte[] DenseDots = """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 256">
          <path d="M-1000000 128 H1000000" fill="none" stroke="#123" stroke-width="8"
                stroke-linecap="round" stroke-dasharray="0 .0001"/>
        </svg>
        """u8.ToArray();

    /// <summary>Open paths ending where a zero-length dash repeats at the cycle boundary.</summary>
    private static readonly byte[] CycleEnds = """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 256">
          <path d="M4 24 H503 M4 52 H503 M4 72 H503 M4 100 H503 M4 128 H503 M4 156 H503 M4 184 H503 M4 212 H503"
                fill="none" stroke="#123" stroke-width="8" stroke-linecap="square"
                stroke-dasharray="5 0 0 0" stroke-dashoffset="1"/>
        </svg>
        """u8.ToArray();

    /// <summary>The caller-owned raster.</summary>
    private readonly byte[] _pixels = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>Renders repeated dashed lines and multiple subpaths.</summary>
    /// <returns>The final output byte.</returns>
    [Benchmark]
    public byte RenderLines()
    {
        SvgRenderer.Render(Lines, Size, _pixels, CancellationToken.None);
        return _pixels[^1];
    }

    /// <summary>Renders a closed path with a transformed dashed outline.</summary>
    /// <returns>The final output byte.</returns>
    [Benchmark]
    public byte RenderRoundedRectangle()
    {
        SvgRenderer.Render(RoundedRectangle, Size, _pixels, CancellationToken.None);
        return _pixels[^1];
    }

    /// <summary>Renders a period shorter than a pixel without expanding the repeated geometry.</summary>
    /// <returns>The final output byte.</returns>
    [Benchmark]
    public byte RenderDenseDots()
    {
        SvgRenderer.Render(DenseDots, Size, _pixels, CancellationToken.None);
        return _pixels[^1];
    }

    /// <summary>Renders overlapping dashes with square caps at open path ends.</summary>
    /// <returns>The final output byte.</returns>
    [Benchmark]
    public byte RenderCycleEndCaps()
    {
        SvgRenderer.Render(CycleEnds, Size, _pixels, CancellationToken.None);
        return _pixels[^1];
    }
}
