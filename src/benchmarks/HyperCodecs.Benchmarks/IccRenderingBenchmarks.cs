// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Icc;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures ICC absolute colorimetry and black-point compensation in the packed conversion paths.</summary>
public class IccRenderingBenchmarks
{
    /// <summary>The width of a high-resolution raster row.</summary>
    private const int Pixels = 4096;

    /// <summary>The original packed cyan-magenta-yellow-black samples.</summary>
    private readonly byte[] _inks = new byte[Pixels * IccLookupTestInput.Channels];

    /// <summary>The original packed red-green-blue samples.</summary>
    private readonly byte[] _device = new byte[Pixels * IccLookupTestInput.Outputs];

    /// <summary>The reused destination for the cyan-magenta-yellow-black-to-sRGB lookup.</summary>
    private readonly byte[] _rendered = new byte[Pixels * IccLookupTestInput.Outputs];

    /// <summary>The reused destination for the red-green-blue matrix transform.</summary>
    private readonly IccXyz[] _xyz = new IccXyz[Pixels];

    /// <summary>The original printer profile.</summary>
    private byte[] _lookup = [];

    /// <summary>The original red-green-blue profile.</summary>
    private byte[] _matrix = [];

    /// <summary>The fixed black point mapping used by the compensated conversions.</summary>
    private IccProfileConnectionSpaceAdjustment _compensation;

    /// <summary>Prepares the original profiles and deterministic samples outside each workload.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 1311;
        const double BlackLuminance = 0.125;
        var random = new SeededRandom(Seed);
        random.NextBytes(_inks);
        random.NextBytes(_device);
        _lookup = IccRenderingTestProfile.CreateLookup(staged: true, lab: true, relative: true);
        _matrix = IccRenderingTestProfile.CreateMatrix(CancellationToken.None);
        _compensation = IccProfileConnectionSpaceAdjustment.BlackPointCompensation(BlackLuminance, 0);
    }

    /// <summary>Renders the cyan-magenta-yellow-black row with its media white preserved.</summary>
    [Benchmark]
    public void LookupAbsolute() => RenderLookup(IccLookupIntent.AbsoluteColorimetric, default);

    /// <summary>Renders the cyan-magenta-yellow-black row through the caller's black-point mapping.</summary>
    [Benchmark]
    public void LookupBlackPoint() => RenderLookup(IccLookupIntent.RelativeColorimetric, _compensation);

    /// <summary>Renders the red-green-blue row to absolute XYZ.</summary>
    [Benchmark]
    public void MatrixAbsolute() => RenderMatrix(IccLookupIntent.AbsoluteColorimetric, default);

    /// <summary>Renders the red-green-blue row to XYZ with black-point compensation.</summary>
    [Benchmark]
    public void MatrixBlackPoint() => RenderMatrix(IccLookupIntent.RelativeColorimetric, _compensation);

    /// <summary>Renders the prepared cyan-magenta-yellow-black row to sRGB.</summary>
    /// <param name="intent">The rendering intent for the lookup.</param>
    /// <param name="compensation">The optional mapping for relative rendering.</param>
    private void RenderLookup(IccLookupIntent intent, scoped in IccProfileConnectionSpaceAdjustment compensation)
    {
        var token = CancellationToken.None;
        var profile = IccProfile.Read(_lookup, token);
        IccLookupTransform.Read(profile, intent, compensation, token).TransformToRedGreenBlue(_inks, _rendered, token);
    }

    /// <summary>Renders the prepared red-green-blue row to its D50 connection space.</summary>
    /// <param name="intent">The rendering intent for the matrix transform.</param>
    /// <param name="compensation">The optional mapping for relative rendering.</param>
    private void RenderMatrix(IccLookupIntent intent, scoped in IccProfileConnectionSpaceAdjustment compensation)
    {
        var token = CancellationToken.None;
        var profile = IccProfile.Read(_matrix, token);
        IccMatrixTransform.Read(profile, intent, compensation, token).Transform(_device, _xyz, token);
    }
}
