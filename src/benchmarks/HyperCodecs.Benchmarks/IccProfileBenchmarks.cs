// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures tag validation, matrix selection, and packed red-green-blue conversion.</summary>
public class IccProfileBenchmarks
{
    /// <summary>The number of input samples per pixel.</summary>
    private const int Channels = 3;

    /// <summary>The number of pixels in the reusable conversion tile.</summary>
    private const int Pixels = 4_096;

    /// <summary>The varied red-green-blue samples passed to the matrix transform.</summary>
    private readonly byte[] _redGreenBlue = new byte[Pixels * Channels];

    /// <summary>The reusable output for the color conversion.</summary>
    private readonly IccXyz[] _xyz = new IccXyz[Pixels];

    /// <summary>The independent sRGB profile containing a parametric transfer curve.</summary>
    private byte[] _profile = [];

    /// <summary>Loads a profile and creates the conversion tile outside measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _profile = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-icc-srgb-v4.icc"));
        for (var index = 0; index < _redGreenBlue.Length; index++)
        {
            _redGreenBlue[index] = (byte)index;
        }
    }

    /// <summary>Validates the ICC tag directory and reads the red-green-blue matrix and curves.</summary>
    /// <returns>The number of color channels.</returns>
    [Benchmark]
    public int ReadMatrix() => IccMatrixTransform.Read(IccProfile.Read(_profile, CancellationToken.None), CancellationToken.None).ChannelCount;

    /// <summary>Reads the profile and converts a tile to D50 XYZ without allocating an output.</summary>
    /// <returns>The luminance of the last pixel.</returns>
    [Benchmark]
    public double TransformRedGreenBlue()
    {
        var profile = IccProfile.Read(_profile, CancellationToken.None);
        var transform = IccMatrixTransform.Read(profile, CancellationToken.None);
        transform.Transform(_redGreenBlue, _xyz, CancellationToken.None);
        return _xyz[^1].Y;
    }
}
