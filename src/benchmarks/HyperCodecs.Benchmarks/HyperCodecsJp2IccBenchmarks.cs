// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures restricted ICC profile parsing and conversion of JP2 pixels to sRGB.</summary>
public class HyperCodecsJp2IccBenchmarks
{
    /// <summary>The original JPEG 2000 image without a profile.</summary>
    private byte[] _ordinary = [];

    /// <summary>The same image with a restricted ICC profile.</summary>
    private byte[] _profiled = [];

    /// <summary>The same device colours encoded as 16-bit codes with a restricted profile.</summary>
    private byte[] _native = [];

    /// <summary>The reused straight RGBA raster.</summary>
    private byte[] _pixels = [];

    /// <summary>Gets or sets whether to measure the monochrome rather than RGB transform.</summary>
    [Params(false, true)]
    public bool Gray { get; set; }

    /// <summary>Prepares matched codestreams with and without embedded ICC.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        _ordinary = File.ReadAllBytes(Path.Combine(fixtures, Gray ? Jp2IccInput.Gray : Jp2IccInput.RedGreenBlue));
        var profile = File.ReadAllBytes(Path.Combine(fixtures, Gray ? Jp2IccInput.GrayProfile : Jp2IccInput.RedGreenBlueProfile));
        if (Gray)
        {
            Jp2IccInput.UseLinearGray(profile);
        }
        else
        {
            Jp2IccInput.SwapColorants(profile);
        }

        _profiled = Jp2IccInput.Embed(_ordinary, profile, CancellationToken.None);
        var size = ImageDecoders.GetSize(_ordinary, CancellationToken.None);
        _pixels = new byte[size.RedGreenBlueAlphaByteCount];
        _ = ImageDecoders.Decode(_ordinary, _pixels, CancellationToken.None);
        _native = EncodeNative(size, profile);
    }

    /// <summary>Decodes the original image without colour management.</summary>
    /// <returns>The image dimensions.</returns>
    [Benchmark(Baseline = true)]
    public ImageSize DecodeWithoutProfile() => ImageDecoders.Decode(_ordinary, _pixels, CancellationToken.None);

    /// <summary>Decodes the same image and converts its device colours to sRGB.</summary>
    /// <returns>The image dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeWithProfile() => ImageDecoders.Decode(_profiled, _pixels, CancellationToken.None);

    /// <summary>Reconstructs the 16-bit device codes and applies the profile before rounding the output bytes.</summary>
    /// <returns>The image dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeNativeWithProfile() => ImageDecoders.Decode(_native, _pixels, CancellationToken.None);

    /// <summary>Expands the setup bytes to native 16-bit codes without introducing a colour change.</summary>
    /// <param name="size">The source dimensions.</param>
    /// <param name="profile">The restricted device profile.</param>
    /// <returns>The complete 16-bit JP2 fixture.</returns>
    private byte[] EncodeNative(ImageSize size, byte[] profile)
    {
        var components = Gray ? 1 : PackedRedGreenBlueSamples.PixelBytes;
        var packed = new byte[size.Width * size.Height * components * sizeof(ushort)];
        var output = 0;
        for (var pixel = 0; pixel < _pixels.Length; pixel += ImageSize.PixelBytes)
        {
            for (var component = 0; component < components; component++)
            {
                packed.AsSpan(output, sizeof(ushort)).Fill(_pixels[pixel + component]);
                output += sizeof(ushort);
            }
        }

        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedJp2(
            packed,
            new(size, components, Jpeg2000SamplePrecision.WordBits),
            Jpeg2000EncodingOptions.Default,
            new(Jpeg2000ColorSpace.Automatic, Jpeg2000AlphaAssociation.None, profile),
            writer,
            CancellationToken.None);
        return writer.WrittenSpan.ToArray();
    }
}
