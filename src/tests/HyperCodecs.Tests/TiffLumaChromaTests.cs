// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks TIFF 6.0 Section 21 with independent sample units.</summary>
public class TiffLumaChromaTests
{
    /// <summary>The code for a neutral chroma component.</summary>
    private const byte Neutral = 128;

    /// <summary>Checks coloured pixels in both a vector and the scalar tail, or in separate planes.</summary>
    /// <param name="planar">Whether each component has its own strip.</param>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>The full-resolution color check.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DecodeFullChromaMatchesRedGreenBlueReference(bool planar, CancellationToken cancellationToken)
    {
        const int Components = 3;
        const int RedChroma = 2;
        const byte ChromaBlue = 136;
        const byte ChromaRed = 140;
        var luma = Convert.FromHexString("50575E656C737A");
        var packed = new byte[luma.Length * Components];
        for (var x = 0; x < luma.Length; x++)
        {
            var pixel = packed.AsSpan(x * Components, Components);
            pixel[0] = luma[x];
            pixel[1] = ChromaBlue;
            pixel[RedChroma] = ChromaRed;
        }

        var size = new ImageSize(luma.Length, 1);
        var segments = planar
            ? new[] { luma, Enumerable.Repeat(ChromaBlue, luma.Length).ToArray(), Enumerable.Repeat(ChromaRed, luma.Length).ToArray() }
            : [packed];
        var file = TiffLumaChromaFixture.Create(new(size, new(1, 1), 1, false, planar, 1, false), segments, false);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(ImageDecoders.Decode(file, pixels, cancellationToken)).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(pixels)).IsEqualTo("61455EFF684C65FF6F536CFF765A73FF7D617AFF846881FF8B6F88FF");
    }

    /// <summary>Checks the phase shift and filtering across two independently stored strips.</summary>
    /// <param name="positioning">The TIFF chroma positioning.</param>
    /// <param name="offsets">The expected offset from neutral blue chroma along either axis.</param>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>The chroma phase check.</returns>
    [Test]
    [Arguments(1U, new byte[] { 0, 2, 6, 10, 14, 18, 22, 24 })]
    [Arguments(2U, new byte[] { 0, 4, 8, 12, 16, 20, 24, 24 })]
    public async Task DecodeUsesDeclaredPhaseAcrossStripBoundary(uint positioning, byte[] offsets, CancellationToken cancellationToken)
    {
        const byte Luma = 80;
        const int VerticalDelta = 8;
        const int Height = 4;
        const int Subsample = 2;
        var size = new ImageSize(offsets.Length, Height);
        var file = TiffLumaChromaFixture.Create(
            new(size, new(Subsample, Subsample), Subsample, false, false, positioning, false),
            [Convert.FromHexString("505050508080505050508880505050509080505050509880"),
             Convert.FromHexString("50505050888050505050908050505050988050505050A080")],
            false);
        var actual = new byte[size.RedGreenBlueAlphaByteCount];
        var expected = new byte[actual.Length];
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                const double ChromaBlueToGreen = 0.344136;
                const double ChromaBlueToBlue = 1.772;
                var chromaBlue = offsets[x] + Math.Min((int)offsets[y], VerticalDelta);
                var pixel = expected.AsSpan(((y * size.Width) + x) * ImageSize.PixelBytes);
                pixel[0] = Luma;
                pixel[1] = (byte)Math.Round(Luma - (chromaBlue * ChromaBlueToGreen));
                const int Blue = 2;
                pixel[Blue] = (byte)Math.Round(Luma + (chromaBlue * ChromaBlueToBlue));
                pixel[ImageSize.PixelBytes - 1] = byte.MaxValue;
            }
        }

        await Assert.That(ImageDecoders.Decode(file, actual, cancellationToken)).IsEqualTo(size);
        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Decodes separate Deflate planes and expands studio-range Y before converting to red-green-blue.</summary>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>The decoded range check.</returns>
    [Test]
    public async Task DecodePlanarDeflateUsesReferenceBlackAndWhite(CancellationToken cancellationToken)
    {
        const int Side = 2;
        const byte Black = 16;
        const byte White = 235;
        var size = new ImageSize(Side, Side);
        var file = TiffLumaChromaFixture.Create(new(size, size, Side, false, true, 1, true), [[Black, White, White, Black], [Neutral], [Neutral]], true);
        var actual = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(ImageDecoders.Decode(file, actual, cancellationToken)).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(actual)).IsEqualTo("000000FFFFFFFFFFFFFFFFFF000000FF");
    }

    /// <summary>Checks that padded edge tiles write only the visible output.</summary>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>The clipped tile checks.</returns>
    [Test]
    public async Task DecodeCropsRightAndBottomTiles(CancellationToken cancellationToken)
    {
        const int Side = 16;
        const int Sampling = 4;
        const byte TopLeft = 15;
        const byte TopRight = 30;
        const byte BottomLeft = 45;
        const byte BottomRight = 60;
        var size = new ImageSize(Side + 1, Side + 1);
        var tile = new ImageSize(Side, Side);
        var factors = new ImageSize(Sampling, Sampling);
        var file = TiffLumaChromaFixture.Create(
            new(size, factors, Side, true, false, 1, false),
            [NeutralStrip(tile, factors, TopLeft), NeutralStrip(tile, factors, TopRight), NeutralStrip(tile, factors, BottomLeft), NeutralStrip(tile, factors, BottomRight)],
            false);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(ImageDecoders.Decode(file, pixels, cancellationToken)).IsEqualTo(size);
        await Assert.That(pixels[Side * ImageSize.PixelBytes]).IsEqualTo(TopRight);
        await Assert.That(pixels[Side * size.Width * ImageSize.PixelBytes]).IsEqualTo(BottomLeft);
        await Assert.That(pixels[^ImageSize.PixelBytes]).IsEqualTo(BottomRight);
    }

    /// <summary>Rejects invalid positioning and a segment shorter than its sampling unit.</summary>
    /// <param name="positioning">The positioning stored in the directory.</param>
    /// <param name="samples">The stored sample count.</param>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>The malformed input check.</returns>
    [Test]
    [Arguments(3U, 6)]
    [Arguments(1U, 5)]
    public async Task DecodeRejectsInvalidSegment(uint positioning, int samples, CancellationToken cancellationToken)
    {
        const int Side = 2;
        var size = new ImageSize(Side, Side);
        var file = TiffLumaChromaFixture.Create(new(size, size, Side, false, false, positioning, false), [new byte[samples]], false);
        var actual = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(file, actual, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks neutral strips across arbitrary image sizes, sampling factors and component codes.</summary>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>The sampling property check.</returns>
    [Test]
    public async Task DecodeGeneratedUnitsPreservesNeutralPixels(CancellationToken cancellationToken)
    {
        const int SideLimit = 25;
        const int MaximumShift = 2;
        const int Cases = 250;
        var dimensions = Gen.Select(Gen.Int[1, SideLimit], Gen.Int[1, SideLimit], static (width, height) => new ImageSize(width, height));
        var sampling = Gen.Select(Gen.Int[0, MaximumShift], Gen.Int[0, MaximumShift], static (x, y) => new ImageSize(1 << Math.Max(x, y), 1 << Math.Min(x, y)));
        var inputs = Gen.Select(dimensions, sampling, Gen.Byte, static (size, factors, luma) => new NeutralCase(size, factors, luma));
        await Assert.That(() => inputs.Sample(input => IsNeutral(input, cancellationToken), iter: Cases, threads: 1)).ThrowsNothing();
    }

    /// <summary>Creates complete interleaved units with neutral chroma and constant luma.</summary>
    /// <param name="size">The visible dimensions.</param>
    /// <param name="sampling">The size of one sampling unit.</param>
    /// <param name="luma">The luma code to repeat.</param>
    /// <returns>The interleaved sampling units.</returns>
    private static byte[] NeutralStrip(ImageSize size, ImageSize sampling, byte luma)
    {
        const int Chromas = 2;
        var lumas = sampling.Width * sampling.Height;
        var unit = lumas + Chromas;
        var across = (size.Width + sampling.Width - 1) / sampling.Width;
        var down = (size.Height + sampling.Height - 1) / sampling.Height;
        var segment = new byte[across * down * unit];
        segment.AsSpan().Fill(Neutral);
        for (var offset = 0; offset < segment.Length; offset += unit)
        {
            segment.AsSpan(offset, lumas).Fill(luma);
        }

        return segment;
    }

    /// <summary>Verifies one neutral fixture and the surrounding destination guards.</summary>
    /// <param name="input">The dimensions, sampling and luma.</param>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>Whether all pixels and the guards are correct.</returns>
    private static bool IsNeutral(NeutralCase input, CancellationToken cancellationToken)
    {
        const int Guards = 2;
        var (size, sampling, luma) = input;
        var file = TiffLumaChromaFixture.Create(new(size, sampling, size.Height, false, false, 1, false), [NeutralStrip(size, sampling, luma)], false);
        var output = new byte[size.RedGreenBlueAlphaByteCount + Guards];
        var pixels = output.AsSpan(1, size.RedGreenBlueAlphaByteCount);
        if (ImageDecoders.Decode(file, pixels, cancellationToken) != size || output[0] != 0 || output[^1] != 0)
        {
            return false;
        }

        ReadOnlySpan<byte> expected = [luma, luma, luma, byte.MaxValue];
        while (!pixels.IsEmpty)
        {
            if (!pixels[..ImageSize.PixelBytes].SequenceEqual(expected))
            {
                return false;
            }

            pixels = pixels[ImageSize.PixelBytes..];
        }

        return true;
    }

    /// <summary>Generated input for the neutral-sample property.</summary>
    /// <param name="Size">The visible dimensions.</param>
    /// <param name="Sampling">The dimensions of one sampling unit.</param>
    /// <param name="Luma">The repeated luma code.</param>
    private readonly record struct NeutralCase(ImageSize Size, ImageSize Sampling, byte Luma);
}
