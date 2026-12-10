// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Icc;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures ICC absolute colorimetry and black-point compensation in the packed conversion paths.</summary>
public class IccRenderingBenchmarks
{
    /// <summary>The width of a high-resolution raster row.</summary>
    private const int Pixels = 4096;

    /// <summary>The bits in one device sample.</summary>
    private const int ByteBits = 8;

    /// <summary>The original packed cyan-magenta-yellow-black samples.</summary>
    private readonly byte[] _inks = new byte[Pixels * IccLookupTestInput.Channels];

    /// <summary>The original packed red-green-blue samples.</summary>
    private readonly byte[] _device = new byte[Pixels * IccLookupTestInput.Outputs];

    /// <summary>The reused destination for the cyan-magenta-yellow-black-to-sRGB lookup.</summary>
    private readonly byte[] _rendered = new byte[Pixels * IccLookupTestInput.Outputs];

    /// <summary>The reused destination for the red-green-blue matrix transform.</summary>
    private readonly IccXyz[] _xyz = new IccXyz[Pixels];

    /// <summary>The smooth row: runs of one colour, as in flat artwork.</summary>
    private readonly byte[] _flatInks = new byte[Pixels * IccLookupTestInput.Channels];

    /// <summary>The reused blue-green-red-alpha destination for the prepared lookup.</summary>
    private readonly byte[] _blueGreenRedAlpha = new byte[Pixels * ImageSize.PixelBytes];

    /// <summary>The original printer profile.</summary>
    private byte[] _lookup = [];

    /// <summary>The original red-green-blue profile.</summary>
    private byte[] _matrix = [];

    /// <summary>The fixed black point mapping used by the compensated conversions.</summary>
    private IccProfileConnectionSpaceAdjustment _compensation;

    /// <summary>The printer profile's lookup prepared once with black-point compensation.</summary>
    private IccPreparedLookup? _prepared;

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
        _prepared = PrepareLookup();
        const int RunPixels = 64;
        for (var pixel = 0; pixel < Pixels; pixel++)
        {
            _inks.AsSpan((pixel / RunPixels) * RunPixels * IccLookupTestInput.Channels, IccLookupTestInput.Channels).CopyTo(_flatInks.AsSpan(pixel * IccLookupTestInput.Channels));
        }
    }

    /// <summary>Returns the prepared lookup's pooled tables.</summary>
    [GlobalCleanup]
    public void Cleanup() => _prepared?.Dispose();

    /// <summary>Prepares the printer profile's sRGB grid, the one-off cost before any rows.</summary>
    /// <returns>The prepared lookup, disposed so its tables return to the pool.</returns>
    [Benchmark]
    public int PrepareLookupBlackPoint()
    {
        using var prepared = PrepareLookup();
        return prepared.ChannelCount;
    }

    /// <summary>Renders the random cyan-magenta-yellow-black row through the prepared grid.</summary>
    [Benchmark]
    public void PreparedLookupBlackPoint() => _prepared!.TransformToBlueGreenRedAlpha(_inks, [], _blueGreenRedAlpha, CancellationToken.None);

    /// <summary>Renders the flat row, runs of 64 equal pixels, through the prepared grid.</summary>
    [Benchmark]
    public void PreparedLookupFlatRow() => _prepared!.TransformToBlueGreenRedAlpha(_flatInks, [], _blueGreenRedAlpha, CancellationToken.None);

    /// <summary>Renders the flat row through the per-row transform, for the repeated-pixel comparison.</summary>
    [Benchmark]
    public void LookupFlatRow()
    {
        var token = CancellationToken.None;
        var profile = IccProfile.Read(_lookup, token);
        IccLookupTransform.Read(profile, IccLookupIntent.RelativeColorimetric, _compensation, token)
            .TransformToBlueGreenRedAlpha(new(_flatInks, Pixels, ByteBits), _blueGreenRedAlpha, token);
    }

    /// <summary>Renders the random row through the per-row blue-green-red-alpha transform the prepared grid replaces.</summary>
    [Benchmark]
    public void LookupBlueGreenRedAlpha()
    {
        var token = CancellationToken.None;
        var profile = IccProfile.Read(_lookup, token);
        IccLookupTransform.Read(profile, IccLookupIntent.RelativeColorimetric, _compensation, token)
            .TransformToBlueGreenRedAlpha(new(_inks, Pixels, ByteBits), _blueGreenRedAlpha, token);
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

    /// <summary>Prepares the printer profile with black-point compensation.</summary>
    /// <returns>The prepared lookup.</returns>
    /// <exception cref="InvalidOperationException">The profile does not prepare.</exception>
    private IccPreparedLookup PrepareLookup()
    {
        var token = CancellationToken.None;
        var profile = IccProfile.Read(_lookup, token);
        return IccLookupTransform.Read(profile, IccLookupIntent.RelativeColorimetric, _compensation, token).Prepare(token)
            ?? throw new InvalidOperationException("The benchmark profile should prepare.");
    }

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
