// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Verifies e-sRGB conversion when the chroma planes need sampling expansion.</summary>
public sealed class Jpeg2000ExtendedRedGreenBlueSubsampledTests
{
    /// <summary>The e-sRGB white code at a 10-bit precision.</summary>
    private const int ExtendedWhite = 894;

    /// <summary>The 10-bit precision of the codes.</summary>
    private const int Depth = 10;

    /// <summary>The width of the image.</summary>
    private const int Width = 4;

    /// <summary>The horizontal spacing of the chroma planes.</summary>
    private const int Spacing = 2;

    /// <summary>Expands horizontally subsampled ROMM planes before the toe curve.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_SubsampledRommRedGreenBlue_ExpandsEachPlane(CancellationToken token)
    {
        var size = new ImageSize(Width, 1);
        var half = new ImageSize(Width / Spacing, 1);
        var precision = new Jpeg2000SamplePrecision(Depth, false);
        ReadOnlySpan<Jpeg2000ComponentPlane> planes =
        [
            new(size, 0, 0, 0, 1, 1, precision),
            new(half, Width, 0, 0, Spacing, 1, precision),
            new(half, Width + (Width / Spacing), 0, 0, Spacing, 1, precision),
        ];
        var samples = new int[Width + (Width / Spacing) + (Width / Spacing)];
        samples.AsSpan().Fill(ExtendedWhite);
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarJpx(samples, size, planes, Jpeg2000EncodingOptions.Default, new(Jpeg2000ColorSpace.RommRedGreenBlue, default, default), writer, token);

        var image = ImageDecoders.Load(writer.WrittenMemory, token);

        await Assert.That(image.Size).IsEqualTo(size);
    }

    /// <summary>Expands horizontally subsampled planes before converting to display bytes.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_SubsampledExtendedSrgb_ExpandsEachPlane(CancellationToken token)
    {
        var size = new ImageSize(Width, 1);
        var half = new ImageSize(Width / Spacing, 1);
        var precision = new Jpeg2000SamplePrecision(Depth, false);
        ReadOnlySpan<Jpeg2000ComponentPlane> planes =
        [
            new(size, 0, 0, 0, 1, 1, precision),
            new(half, Width, 0, 0, Spacing, 1, precision),
            new(half, Width + (Width / Spacing), 0, 0, Spacing, 1, precision),
        ];
        var samples = new int[Width + (Width / Spacing) + (Width / Spacing)];
        samples.AsSpan().Fill(ExtendedWhite);
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarJpx(samples, size, planes, Jpeg2000EncodingOptions.Default, new(Jpeg2000ColorSpace.ExtendedSrgb, default, default), writer, token);

        var image = ImageDecoders.Load(writer.WrittenMemory, token);

        await Assert.That(image.Size).IsEqualTo(size);
        await Assert.That(image.Pixels.Span.ToArray().All(static value => value == byte.MaxValue)).IsTrue();
    }
}
