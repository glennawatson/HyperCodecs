// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures tag validation, matrix selection, and packed RGB conversion.</summary>
public class IccProfileBenchmarks
{
    /// <summary>The number of input samples per pixel.</summary>
    private const int Channels = 3;

    /// <summary>The number of pixels in the reusable conversion tile.</summary>
    private const int Pixels = 4_096;

    /// <summary>The varied RGB samples passed to the matrix transform.</summary>
    private readonly byte[] _rgb = new byte[Pixels * Channels];

    /// <summary>The reusable output for the color conversion.</summary>
    private readonly IccXyz[] _xyz = new IccXyz[Pixels];

    /// <summary>The independent sRGB profile containing a parametric transfer curve.</summary>
    private byte[] _profile = [];

    /// <summary>Loads a profile and creates the conversion tile outside measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _profile = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-icc-srgb-v4.icc"));
        for (var i = 0; i < _rgb.Length; i++)
        {
            _rgb[i] = (byte)i;
        }
    }

    /// <summary>Validates the ICC tag directory and reads the RGB matrix and curves.</summary>
    /// <returns>The number of color channels.</returns>
    [Benchmark]
    public int ReadMatrix() => IccMatrixTransform.Read(IccProfile.Read(_profile, CancellationToken.None), CancellationToken.None).ChannelCount;

    /// <summary>Reads the profile and converts a tile to D50 XYZ without allocating an output.</summary>
    /// <returns>The luminance of the last pixel.</returns>
    [Benchmark]
    public double TransformRgb()
    {
        var profile = IccProfile.Read(_profile, CancellationToken.None);
        var transform = IccMatrixTransform.Read(profile, CancellationToken.None);
        transform.Transform(_rgb, _xyz, CancellationToken.None);
        return _xyz[^1].Y;
    }
}
