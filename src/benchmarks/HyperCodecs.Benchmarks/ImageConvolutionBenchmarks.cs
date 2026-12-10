// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures convolving a 1080p frame with common kernels.</summary>
public class ImageConvolutionBenchmarks
{
    /// <summary>The frame size.</summary>
    private static readonly ImageSize Size = new(1920, 1080);

    /// <summary>The frame.</summary>
    private byte[] _pixels = [];

    /// <summary>The kernel.</summary>
    private ImageKernel? _kernel;

    /// <summary>Gets or sets the kernel measured.</summary>
    [Params("Sharpen", "Emboss", "Box5")]
    public string Kernel { get; set; } = "Sharpen";

    /// <summary>Prepares the frame and kernel.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 8_117;
        const int Side = 5;
        _pixels = BenchmarkPixels.Premultiplied(Size, Seed);
        var box = new float[Side * Side];
        box.AsSpan().Fill(1);
        _kernel = Kernel switch
        {
            "Emboss" => ImageKernels.Emboss,
            "Box5" => ImageKernel.Create(Side, Side, box),
            _ => ImageKernels.Sharpen,
        };
    }

    /// <summary>Convolves the frame.</summary>
    /// <returns>The first byte, so the work is observed.</returns>
    [Benchmark]
    public byte Apply()
    {
        ImageConvolution.Apply(_pixels, ImageBufferLayout.Packed(Size), _kernel!, CancellationToken.None);
        return _pixels[0];
    }
}
