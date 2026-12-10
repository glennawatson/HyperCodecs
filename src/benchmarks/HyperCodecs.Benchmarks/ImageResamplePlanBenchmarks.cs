// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures resizing a 1080p frame to 720p with weights worked out once against working them out for every frame.</summary>
public class ImageResamplePlanBenchmarks
{
    /// <summary>The source size.</summary>
    private static readonly ImageSize Source = new(1920, 1080);

    /// <summary>The result size.</summary>
    private static readonly ImageSize Result = new(1280, 720);

    /// <summary>The source pixels.</summary>
    private byte[] _source = [];

    /// <summary>The result pixels.</summary>
    private byte[] _result = [];

    /// <summary>The plan.</summary>
    private ImageResamplePlan? _plan;

    /// <summary>Gets or sets the curve.</summary>
    [Params(ImageResampleKernel.Triangle, ImageResampleKernel.Lanczos3)]
    public ImageResampleKernel Kernel { get; set; }

    /// <summary>Prepares the frames and the plan.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 3_331;
        _source = BenchmarkPixels.Premultiplied(Source, Seed);
        _result = new byte[Result.RedGreenBlueAlphaByteCount];
        _plan = ImageResamplePlan.Create(Source, Result, Kernel);
    }

    /// <summary>Returns the plan's weights.</summary>
    [GlobalCleanup]
    public void Cleanup() => _plan?.Dispose();

    /// <summary>Resizes with the plan.</summary>
    /// <returns>The first byte, so the work is observed.</returns>
    [Benchmark]
    public byte Planned()
    {
        ImageResample.Copy(_source, ImageBufferLayout.Packed(Source), _result, ImageBufferLayout.Packed(Result), _plan!, CancellationToken.None);
        return _result[0];
    }

    /// <summary>Resizes, working the weights out again.</summary>
    /// <returns>The first byte, so the work is observed.</returns>
    [Benchmark]
    public byte OneOff()
    {
        ImageResample.Copy(_source, ImageBufferLayout.Packed(Source), _result, ImageBufferLayout.Packed(Result), Kernel, CancellationToken.None);
        return _result[0];
    }
}
