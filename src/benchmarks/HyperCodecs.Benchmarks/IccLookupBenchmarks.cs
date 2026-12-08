// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Icc;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures direct ICC lookup evaluation on an interleaved cyan-magenta-yellow-black image row.</summary>
public class IccLookupBenchmarks
{
    /// <summary>The width of a high-resolution image row.</summary>
    private const int Pixels = 4096;

    /// <summary>The interleaved device channels.</summary>
    private readonly byte[] _source = new byte[Pixels * IccLookupTestInput.Channels];

    /// <summary>The reused packed colour output.</summary>
    private readonly byte[] _destination = new byte[Pixels * IccLookupColorLookupTable.ProfileConnectionSpaceChannels];

    /// <summary>The profile with byte lookup tables.</summary>
    private byte[] _eightBit = [];

    /// <summary>The profile with word lookup tables.</summary>
    private byte[] _sixteenBit = [];

    /// <summary>The AToB pipeline with a byte colour lookup table.</summary>
    private byte[] _pipelineEightBit = [];

    /// <summary>The AToB pipeline with a word colour lookup table.</summary>
    private byte[] _pipelineSixteenBit = [];

    /// <summary>Prepares deterministic device samples and both original ICC profiles.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 1083;
        new SeededRandom(Seed).NextBytes(_source);
        _eightBit = IccLookupTestInput.Create(wide: false, lab: true);
        _sixteenBit = IccLookupTestInput.Create(wide: true, lab: true);
        _pipelineEightBit = IccAToBTestInput.Create(wide: false, matrix: true, lab: false);
        _pipelineSixteenBit = IccAToBTestInput.Create(wide: true, matrix: true, lab: false);
    }

    /// <summary>Renders with the eight-bit table encoding.</summary>
    [Benchmark]
    public void TransformEightBit() => Render(_eightBit);

    /// <summary>Renders with the sixteen-bit table encoding.</summary>
    [Benchmark]
    public void TransformSixteenBit() => Render(_sixteenBit);

    /// <summary>Renders through all five ICC v4 AToB stages with an eight-bit table.</summary>
    [Benchmark]
    public void TransformAToBEightBit() => Render(_pipelineEightBit);

    /// <summary>Renders through all five ICC v4 AToB stages with a sixteen-bit table.</summary>
    [Benchmark]
    public void TransformAToBSixteenBit() => Render(_pipelineSixteenBit);

    /// <summary>Reads a borrowed profile and converts one row into its reused destination.</summary>
    /// <param name="profile">The generated cyan-magenta-yellow-black profile.</param>
    private void Render(ReadOnlySpan<byte> profile)
    {
        var token = CancellationToken.None;
        IccLookupTransform.Read(IccProfile.Read(profile, token), token).TransformToRedGreenBlue(_source, _destination, token);
    }
}
