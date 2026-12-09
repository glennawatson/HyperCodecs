// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures CIELab row conversion and complete JPX Lab image decoding.</summary>
public class Jpeg2000LabRowsBenchmarks
{
    /// <summary>The number of pixels in each measured row.</summary>
    private const int Width = 4096;

    /// <summary>The blue-yellow channel index.</summary>
    private const int BlueOffset = PackedRedGreenBlueSamples.PixelBytes - 1;

    /// <summary>The opacity channel index.</summary>
    private const int Alpha = ImageSize.PixelBytes - 1;

    /// <summary>A shared output buffer for the RGB pixels.</summary>
    private readonly byte[] _redGreenBlue = new byte[Width * PackedRedGreenBlueSamples.PixelBytes];

    /// <summary>A shared output buffer for a separate opacity row.</summary>
    private readonly byte[] _alpha = new byte[Width];

    /// <summary>Receives a complete decoded Lab raster.</summary>
    private readonly byte[] _redGreenBlueAlpha = new byte[Width * ImageSize.PixelBytes];

    /// <summary>The predecoded component buffers, indexed by component.</summary>
    private readonly int[] _samples = new int[Width * ImageSize.PixelBytes];

    /// <summary>The planar layout of each component.</summary>
    private readonly Jpeg2000ComponentPlane[] _planes = new Jpeg2000ComponentPlane[ImageSize.PixelBytes];

    /// <summary>The encoded file carrying the layout and CIELab declaration.</summary>
    private byte[] _file = [];

    /// <summary>The common reference grid of the decoded planes.</summary>
    private Jpeg2000PlanarInformation _information;

    /// <summary>Creates a reproducible native 16-bit JPX Lab row with a mix of opacity values.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 2871;
        const int Depth = sizeof(ushort) * Jpeg2000SamplePrecision.ByteBits;
        var random = new SeededRandom(Seed);
        var packed = new byte[_samples.Length * sizeof(ushort)];
        random.NextBytes(packed);
        for (var x = 0; x < Width; x++)
        {
            var pixel = packed.AsSpan(x * ImageSize.PixelBytes * sizeof(ushort));
            var alpha = BinaryPrimitives.ReadUInt16BigEndian(pixel[(Alpha * sizeof(ushort))..]);
            Premultiply(pixel, alpha);
        }

        var writer = new ArrayBufferWriter<byte>();
        var options = new Jpeg2000FileOptions(Jpeg2000ColorSpace.CieLab, Jpeg2000AlphaAssociation.Premultiplied, default);
        var token = CancellationToken.None;
        Jpeg2000Encoder.EncodePackedJpx(packed, new(new(Width, 1), ImageSize.PixelBytes, Depth), Jpeg2000EncodingOptions.Default, options, writer, token);
        _file = writer.WrittenSpan.ToArray();
        var metadata = Jpeg2000Decoder.GetFileMetadata(_file, token);
        _information = Jpeg2000Decoder.GetPlanarInformation(metadata.Codestream, _planes, token);
        _ = Jpeg2000Decoder.DecodePlanar(metadata.Codestream, _samples, token);
    }

    /// <summary>Projects three native Lab channels directly to packed sRGB.</summary>
    [Benchmark]
    public void StraightRow() => CreateRows().CopyLabRowAsRedGreenBlue(0, new(0, 1, BlueOffset, null), _redGreenBlue, CancellationToken.None);

    /// <summary>Removes native opacity before the Lab conversion and returns the separate alpha row.</summary>
    [Benchmark]
    public void AssociatedRow() => CreateRows().CopyLabRowAsRedGreenBlue(0, new(0, 1, BlueOffset, null), _redGreenBlue, Alpha, true, _alpha, CancellationToken.None);

    /// <summary>Decodes the JPX image and projects the original Lab and opacity samples into RGBA.</summary>
    /// <returns>The decoded image dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeAssociatedRaster() => ImageDecoders.Decode(_file, _redGreenBlueAlpha, CancellationToken.None);

    /// <summary>Applies native opacity to the three colour channels.</summary>
    /// <param name="pixel">The first byte of this pixel.</param>
    /// <param name="alpha">The native opacity value.</param>
    private static void Premultiply(Span<byte> pixel, ushort alpha)
    {
        for (var channel = 0; channel < PackedRedGreenBlueSamples.PixelBytes; channel++)
        {
            var sample = pixel[(channel * sizeof(ushort))..];
            var value = BinaryPrimitives.ReadUInt16BigEndian(sample);
            BinaryPrimitives.WriteUInt16BigEndian(sample, (ushort)((uint)value * alpha / ushort.MaxValue));
        }
    }

    /// <summary>Constructs the native row reader over existing inputs.</summary>
    /// <returns>The row reader.</returns>
    private Jpeg2000SampleRows CreateRows() => Jpeg2000SampleRows.Create(Jpeg2000Decoder.GetFileMetadata(_file, CancellationToken.None), _information, _planes, _samples, [], CancellationToken.None);
}
