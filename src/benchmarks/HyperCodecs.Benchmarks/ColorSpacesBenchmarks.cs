// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Imaging;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures reading and making colours in other colour spaces, mixing them, and premultiplying them, over many colours.</summary>
public class ColorSpacesBenchmarks
{
    /// <summary>The colours each run converts.</summary>
    private const int Count = 4_096;

    /// <summary>The contrast text needs.</summary>
    private const double TextContrast = 4.5;

    /// <summary>The colours.</summary>
    private readonly uint[] _colors = new uint[Count];

    /// <summary>The same colours by hue, saturation and value.</summary>
    private readonly HsvColor[] _hsv = new HsvColor[Count];

    /// <summary>Makes the colours.</summary>
    [GlobalSetup]
    public void Setup()
    {
        // Steps by an odd number visit every kind of colour in an order the branch predictor cannot learn.
        const uint Step = 2_654_435_769;
        for (var i = 0; i < Count; i++)
        {
            _colors[i] = (uint)i * Step;
            _hsv[i] = HsvColors.FromArgb(_colors[i], 0);
        }
    }

    /// <summary>Reads each colour as hue, saturation and value.</summary>
    /// <returns>The sum of the hues, so the work is observed.</returns>
    [Benchmark]
    public float ToHsv()
    {
        var sum = 0F;
        foreach (var color in _colors)
        {
            sum += HsvColors.FromArgb(color, 0).Hue;
        }

        return sum;
    }

    /// <summary>Makes each colour from its hue, saturation and value.</summary>
    /// <returns>The colours combined, so the work is observed.</returns>
    [Benchmark]
    public uint FromHsv()
    {
        var all = 0U;
        foreach (var color in _hsv)
        {
            all ^= HsvColors.ToRgb(color);
        }

        return all;
    }

    /// <summary>Mixes each colour with white.</summary>
    /// <returns>The colours combined, so the work is observed.</returns>
    [Benchmark]
    public uint Mix()
    {
        var all = 0U;
        foreach (var color in _colors)
        {
            all ^= ColorMath.Mix(color, uint.MaxValue, TextContrast / Count);
        }

        return all;
    }

    /// <summary>Finds a colour that reads on each colour.</summary>
    /// <returns>The colours combined, so the work is observed.</returns>
    [Benchmark]
    public uint Readable()
    {
        var all = 0U;
        foreach (var color in _colors)
        {
            all ^= ColorMath.Readable(ColorMath.Opaque, color, TextContrast);
        }

        return all;
    }

    /// <summary>Premultiplies each colour for a vertex of a graphics card.</summary>
    /// <returns>The colours combined, so the work is observed.</returns>
    [Benchmark]
    public uint Premultiply()
    {
        var all = 0U;
        foreach (var color in _colors)
        {
            all ^= PremultipliedColor.ToVertexColor(color);
        }

        return all;
    }
}
