// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures direct JP2 output with grayscale, straight and premultiplied opacity.</summary>
public class HyperCodecsJp2OpacityBenchmarks
{
    /// <summary>The published four-component image with image-wide straight opacity.</summary>
    private const string RedGreenBlueAlphaFixture = "image-jpeg2000-alpha.jp2";

    /// <summary>The published grayscale codeword used to construct a two-component JP2.</summary>
    private const string GrayFixture = "image-jpeg2000.j2k";

    /// <summary>Exercises the grayscale and opacity output path.</summary>
    private const string Gray = "Gray";

    /// <summary>Uses the normal straight RGBA path.</summary>
    private const string Straight = "Straight";

    /// <summary>Exercises recovering straight colours from nonuniform premultiplied samples.</summary>
    private const string Premultiplied = "Premultiplied";

    /// <summary>The encoded input reused between invocations.</summary>
    private byte[] _encoded = [];

    /// <summary>The caller's reused RGBA8 surface.</summary>
    private byte[] _pixels = [];

    /// <summary>Gets or sets the colour and opacity layout.</summary>
    [Params(Gray, Straight, Premultiplied)]
    public string Layout { get; set; } = Straight;

    /// <summary>Prepares the codestream and caller's packed output buffer.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", Layout == Gray ? GrayFixture : RedGreenBlueAlphaFixture);
        var source = File.ReadAllBytes(fixture);
        _encoded = Layout == Gray ? Jp2OpacityInput.BuildGray(source, empty: false, premultiplied: false, CancellationToken.None) : source;
        if (Layout == Premultiplied)
        {
            const ushort PremultipliedType = 2;
            var opacity = Jp2OpacityInput.FindOpacity(_encoded);
            BinaryPrimitives.WriteUInt16BigEndian(_encoded.AsSpan(opacity + Jp2OpacityInput.TypeOffset), PremultipliedType);
        }

        _pixels = new byte[ImageDecoders.GetSize(_encoded, CancellationToken.None).RedGreenBlueAlphaByteCount];
    }

    /// <summary>Decodes the image with opacity into a caller-owned raster.</summary>
    /// <returns>The image dimensions.</returns>
    [Benchmark]
    public ImageSize Decode() => ImageDecoders.Decode(_encoded, _pixels, CancellationToken.None);
}
