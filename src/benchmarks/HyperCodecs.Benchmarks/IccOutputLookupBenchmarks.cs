// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Icc;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures ICC device output rows and printer black estimation.</summary>
public class IccOutputLookupBenchmarks
{
    /// <summary>The number of interleaved output pixels in a high-resolution row.</summary>
    private const int Pixels = 4096;

    /// <summary>The reused connection-space row.</summary>
    private readonly IccXyz[] _input = new IccXyz[Pixels];

    /// <summary>The reused device output.</summary>
    private readonly float[] _output = new float[Pixels * IccDeviceSpace.InkChannels];

    /// <summary>The borrowed ICC v4 lookup when converting.</summary>
    private byte[] _modern = [];

    /// <summary>The borrowed ICC v2-compatible tag when converting.</summary>
    private byte[] _legacy = [];

    /// <summary>Builds deterministic XYZ samples and original printer profiles outside the measured loop.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 1917;
        const int Domain = ushort.MaxValue + 1;
        const double Unit = 1.0 / ushort.MaxValue;
        var random = new SeededRandom(Seed);
        for (var index = 0; index < _input.Length; index++)
        {
            _input[index] = new(random.Next(Domain) * Unit * IccLookupProfileConnectionSpace.WhiteX, random.Next(Domain) * Unit, random.Next(Domain) * Unit * IccLookupProfileConnectionSpace.WhiteZ);
        }

        _modern = IccOutputTestProfile.Create(modern: true, wide: true, lab: true, IccDeviceSpace.InkChannels);
        _legacy = IccOutputTestProfile.Create(modern: false, wide: true, lab: true, IccDeviceSpace.InkChannels);
    }

    /// <summary>Renders packed device values from Lab profile connection space through legacy word tables.</summary>
    [Benchmark]
    public void LegacyOutputRow() => Render(_legacy);

    /// <summary>Renders packed device values through all five v4 reverse stages.</summary>
    [Benchmark]
    public void ModernOutputRow() => Render(_modern);

    /// <summary>Derives the black mapping from a legacy profile connection space-to-device-to-profile connection space sample.</summary>
    /// <returns>The prepared connection-space mapping.</returns>
    [Benchmark]
    public IccProfileConnectionSpaceAdjustment LegacyBlackPoint() => Estimate(_legacy);

    /// <summary>Derives the black mapping from a v4 profile connection space-to-device-to-profile connection space sample.</summary>
    /// <returns>The prepared connection-space mapping.</returns>
    [Benchmark]
    public IccProfileConnectionSpaceAdjustment ModernBlackPoint() => Estimate(_modern);

    /// <summary>Estimates source black and prepares a mapping to ideal sRGB.</summary>
    /// <param name="profile">The printer profile being used as an image source.</param>
    /// <returns>The computed profile connection space mapping.</returns>
    private static IccProfileConnectionSpaceAdjustment Estimate(ReadOnlySpan<byte> profile)
    {
        var token = CancellationToken.None;
        return IccProfileConnectionSpaceAdjustment.BlackPointCompensation(IccProfile.Read(profile, token), IccLookupIntent.RelativeColorimetric, 0, token);
    }

    /// <summary>Measures reverse rendering with caller-owned storage.</summary>
    /// <param name="profile">The destination printer profile.</param>
    private void Render(ReadOnlySpan<byte> profile)
    {
        var token = CancellationToken.None;
        IccOutputLookup.Read(IccProfile.Read(profile, token), token).TransformFromXyz(_input, _output, token);
    }
}
