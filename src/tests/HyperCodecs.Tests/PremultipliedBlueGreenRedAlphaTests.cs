// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks conversion from premultiplied page-renderer pixels.</summary>
public sealed class PremultipliedBlueGreenRedAlphaTests
{
    /// <summary>Checks unpremultiplication, transparent pixels and skipped row padding.</summary>
    /// <param name="cancellationToken">Cancels conversion.</param>
    /// <returns>A task that completes after the byte assertions.</returns>
    [Test]
    public async Task CopyFromPremultipliedBlueGreenRedAlpha_UsesStrideAndRounding(CancellationToken cancellationToken)
    {
        const int Side = 2;
        const int Stride = 12;
        byte[] pixels = [0x04, 0x08, 0x0C, 0x10, 0x08, 0x09, 0x0A, 0x00, 0xAA, 0xBB, 0xCC, 0xDD, 0x10, 0x20, 0x30, 0xFF, 0, 0x10, 0x11, 0x10];
        byte[] expected = [0xBF, 0x80, 0x40, 0x10, 0, 0, 0, 0, 0x30, 0x20, 0x10, 0xFF, 0xFF, 0xFF, 0, 0x10];
        var image = RedGreenBlueAlphaImage.CopyFromPremultipliedBlueGreenRedAlpha(new(Side, Side), pixels, Stride, cancellationToken);
        await Assert.That(image.Pixels.Span.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks both numeric input guards before any conversion.</summary>
    /// <param name="cancellationToken">Cancels conversion.</param>
    /// <returns>A task that completes after the guard assertions.</returns>
    [Test]
    public async Task CopyFromPremultipliedBlueGreenRedAlpha_RejectsShortRowsOrBuffer(CancellationToken cancellationToken)
    {
        await Assert.That(() => RedGreenBlueAlphaImage.CopyFromPremultipliedBlueGreenRedAlpha(new(1, 1), [0, 0, 0, 0], 1, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => RedGreenBlueAlphaImage.CopyFromPremultipliedBlueGreenRedAlpha(new(1, 1), [], ImageSize.PixelBytes, cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Compares vector and scalar paths over varying widths, including entirely opaque blocks.</summary>
    /// <param name="cancellationToken">Cancels generated cases.</param>
    [Test]
    public void ConvertRow_VectorAndScalarAgree(CancellationToken cancellationToken)
    {
        const int MaximumWidth = 69;
        const int Samples = 96;
        const int FirstOpaqueBlock = 4;
        Gen.Int[1, MaximumWidth]
            .SelectMany(static width => Gen.Byte.Array[width * ImageSize.PixelBytes])
            .Sample(
                pixels =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    for (var offset = ImageSize.PixelBytes - 1; offset < Math.Min(pixels.Length, FirstOpaqueBlock * ImageSize.PixelBytes); offset += ImageSize.PixelBytes)
                    {
                        pixels[offset] = byte.MaxValue;
                    }

                    var scalar = new byte[pixels.Length];
                    var vector = new byte[pixels.Length];
                    PremultipliedBlueGreenRedAlpha.ConvertRow(pixels, scalar, vectorize: false);
                    PremultipliedBlueGreenRedAlpha.ConvertRow(pixels, vector, vectorize: true);
                    return scalar.AsSpan().SequenceEqual(vector);
                },
                iter: Samples,
                threads: 1);
    }

    /// <summary>Checks every channel and alpha pair against integer rounding, including in-place conversion.</summary>
    /// <param name="cancellationToken">Cancels sample generation.</param>
    /// <returns>A task that completes when all converted samples match.</returns>
    [Test]
    public async Task ConvertRow_AllChannelAndAlphaPairs_MatchScalarInPlace(CancellationToken cancellationToken)
    {
        const int ChannelValues = byte.MaxValue + 1;
        const int Blue = 2;
        const int Alpha = 3;
        var source = new byte[ChannelValues * ChannelValues * ImageSize.PixelBytes];
        for (var alpha = 0; alpha < ChannelValues; alpha++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var sample = 0; sample < ChannelValues; sample++)
            {
                var pixel = ((alpha * ChannelValues) + sample) * ImageSize.PixelBytes;
                source[pixel] = (byte)sample;
                source[pixel + 1] = (byte)(sample ^ alpha);
                source[pixel + Blue] = (byte)(byte.MaxValue - sample);
                source[pixel + Alpha] = (byte)alpha;
            }
        }

        var expected = new byte[source.Length];
        PremultipliedBlueGreenRedAlpha.ConvertRow(source, expected, vectorize: false);
        PremultipliedBlueGreenRedAlpha.ConvertRow(source, source, vectorize: true);
        await Assert.That(source.AsSpan().SequenceEqual(expected)).IsTrue();
    }
}
