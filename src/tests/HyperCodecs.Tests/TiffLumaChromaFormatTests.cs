// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Tiff;
using static HyperCodecs.Tests.TiffTestPage;

namespace HyperCodecs.Tests;

/// <summary>Checks the validation of luma and chroma pages: sampling factors, placement and the colour matrix.</summary>
public sealed class TiffLumaChromaFormatTests
{
    /// <summary>The LumaChromaSubsampling tag.</summary>
    private const ushort Subsampling = 530;

    /// <summary>The PhotometricInterpretation value of luma and chroma.</summary>
    private const uint LumaChroma = 6;

    /// <summary>The number of samples of a luma and chroma page.</summary>
    private const int ThreeSamples = 3;

    /// <summary>The number of bytes in one rational.</summary>
    private const int RationalBytes = 8;

    /// <summary>The red luma weight in thousandths.</summary>
    private const uint RedWeight = 299;

    /// <summary>The green luma weight in thousandths.</summary>
    private const uint GreenWeight = 587;

    /// <summary>The blue luma weight in thousandths.</summary>
    private const uint BlueWeight = 114;

    /// <summary>The denominator of the luma weights.</summary>
    private const uint WeightScale = 1_000;

    /// <summary>The neutral chroma code.</summary>
    private const uint Neutral = 128;

    /// <summary>The bit depth of a 16-bit page.</summary>
    private const uint SixteenBits = 16;

    /// <summary>The cosited chroma positioning value.</summary>
    private const ulong Cosited = 2;

    /// <summary>The value of a chroma positioning that the standard does not define.</summary>
    private const ulong BadPositioning = 3;

    /// <summary>A sampling factor of two.</summary>
    private const int Two = 2;

    /// <summary>A sampling factor of four.</summary>
    private const int Four = 4;

    /// <summary>A sampling factor that the standard does not allow.</summary>
    private const ulong BadFactor = 3;

    /// <summary>A page width that is not a multiple of the sampling.</summary>
    private const int OddWidth = 33;

    /// <summary>A page height that is not a multiple of the sampling.</summary>
    private const int OddHeight = 9;

    /// <summary>The height of a strip.</summary>
    private const int StripHeight = 4;

    /// <summary>The width of a page for the alignment checks.</summary>
    private const int PageWidth = 64;

    /// <summary>The height of a page for the alignment checks.</summary>
    private const int PageHeight = 8;

    /// <summary>The number of reference codes.</summary>
    private const int ReferenceCount = 6;

    /// <summary>The sampling of two luma samples across and down.</summary>
    private static readonly ImageSize TwoByTwo = new(Two, Two);

    /// <summary>Checks that sampling factors are validated against the three that Section 21 allows.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadSampling_Factors_AreChecked()
    {
        await Assert.That(TiffLumaChromaFormat.ReadSampling(Two, Two)).IsEqualTo(TwoByTwo);
        await Assert.That(TiffLumaChromaFormat.ReadSampling(Four, 1)).IsEqualTo(new(Four, 1));
        await Assert.That(static () => TiffLumaChromaFormat.ReadSampling(BadFactor, 1)).Throws<InvalidDataException>();
        await Assert.That(static () => TiffLumaChromaFormat.ReadSampling(Two, BadFactor)).Throws<InvalidDataException>();
        await Assert.That(static () => TiffLumaChromaFormat.ReadSampling(1, Two)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that chroma placement, segment alignment and prediction are validated together.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ValidatePlacement_Layout_IsChecked()
    {
        var whole = new TiffGeometry(new(PageWidth, PageHeight), PageWidth, PageHeight, false);
        var strips = new TiffGeometry(new(PageWidth, PageHeight), PageWidth, StripHeight, false);
        var oddStrips = new TiffGeometry(new(PageWidth, OddHeight * Two), PageWidth, OddHeight, false);
        var oddTiles = new TiffGeometry(new(OddWidth * Two, PageHeight), OddWidth, PageHeight, true);
        await Assert.That(TiffLumaChromaFormat.ValidatePlacement(TwoByTwo, 1, whole, false, false)).IsTrue();
        await Assert.That(TiffLumaChromaFormat.ValidatePlacement(TwoByTwo, Cosited, strips, false, false)).IsFalse();
        await Assert.That(TiffLumaChromaFormat.ValidatePlacement(new(1, 1), 1, whole, false, true)).IsTrue();
        await Assert.That(TiffLumaChromaFormat.ValidatePlacement(TwoByTwo, 1, whole, true, true)).IsTrue();
        await Assert.That(() => TiffLumaChromaFormat.ValidatePlacement(TwoByTwo, BadPositioning, whole, false, false)).Throws<InvalidDataException>();
        await Assert.That(() => TiffLumaChromaFormat.ValidatePlacement(TwoByTwo, 1, oddStrips, false, false)).Throws<InvalidDataException>();
        await Assert.That(() => TiffLumaChromaFormat.ValidatePlacement(TwoByTwo, 1, oddTiles, false, false)).Throws<InvalidDataException>();
        await Assert.That(() => TiffLumaChromaFormat.ValidatePlacement(TwoByTwo, 1, whole, false, true)).Throws<NotSupportedException>();
    }

    /// <summary>Checks that pages with the wrong samples or subsampling field are refused.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_UncompressedLumaChromaWithBadFields_Throws(CancellationToken cancellationToken)
    {
        var sixteen = With(Short(Photometric, LumaChroma), Short(SamplesPerPixel, ThreeSamples), Short(BitsPerSample, SixteenBits, SixteenBits, SixteenBits));
        var fourSamples = With(Short(Photometric, LumaChroma), Short(SamplesPerPixel, ThreeSamples + 1), Short(BitsPerSample, EightBits, EightBits, EightBits, EightBits), Short(ExtraSamples, 0));
        var oneFactor = LumaChromaPage(Short(Subsampling, Two));
        var badFactors = LumaChromaPage(Short(Subsampling, (uint)BadFactor, 1));
        await Assert.That(() => TiffImages.Decode(sixteen, 0, new byte[OutputBytes], cancellationToken)).Throws<NotSupportedException>();
        await Assert.That(() => TiffImages.Decode(fourSamples, 0, new byte[OutputBytes], cancellationToken)).Throws<NotSupportedException>();
        await Assert.That(() => TiffImages.Decode(oneFactor, 0, new byte[OutputBytes], cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(() => TiffImages.Decode(badFactors, 0, new byte[OutputBytes], cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that the colour matrix accepts the defaults and any valid coding ranges.</summary>
    /// <param name="littleEndian">Whether the file is little-endian.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Read_DefaultsAndValidFields_BuildsTheMatrix(bool littleEndian)
    {
        var header = new TiffDirectoryHeader(littleEndian, false, 0);
        var defaults = TiffLumaChromaMatrix.Read(header, [], []);
        var coefficients = Pairs(littleEndian, RedWeight, WeightScale, GreenWeight, WeightScale, BlueWeight, WeightScale);
        var references = Pairs(littleEndian, 0, 1, byte.MaxValue, 1, Neutral, 1, byte.MaxValue, 1, Neutral, 1, byte.MaxValue, 1);
        var explicitValues = TiffLumaChromaMatrix.Read(header, coefficients, references);
        await Assert.That(explicitValues.YBlack).IsEqualTo(defaults.YBlack);
        await Assert.That(explicitValues.ChromaBlueBlack).IsEqualTo(defaults.ChromaBlueBlack);
    }

    /// <summary>Checks that a rational field of the wrong length or with a zero denominator is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_MalformedRationals_ThrowsInvalidData()
    {
        var header = new TiffDirectoryHeader(true, false, 0);
        await Assert.That(() => TiffLumaChromaMatrix.Read(header, new byte[RationalBytes], [])).Throws<InvalidDataException>();
        await Assert.That(() => TiffLumaChromaMatrix.Read(header, [], new byte[ReferenceCount * RationalBytes])).Throws<InvalidDataException>();
    }

    /// <summary>Checks that coefficients and coding ranges that cannot describe a transform are refused.</summary>
    /// <param name="coefficients">The numerator and denominator of each luma coefficient.</param>
    /// <param name="references">The numerator and denominator of each reference code.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(new uint[] { 3, 2, 587, 1_000, 114, 1_000 }, new uint[0])]
    [Arguments(new uint[] { 299, 1_000, 0, 1, 114, 1_000 }, new uint[0])]
    [Arguments(new uint[] { 299, 1_000, 3, 2, 114, 1_000 }, new uint[0])]
    [Arguments(new uint[] { 299, 1_000, 587, 1_000, 3, 2 }, new uint[0])]
    [Arguments(new uint[0], new uint[] { 9, 1, 8, 1, 128, 1, 255, 1, 128, 1, 255, 1 })]
    [Arguments(new uint[0], new uint[] { 0, 1, 255, 1, 128, 1, 100, 1, 128, 1, 255, 1 })]
    [Arguments(new uint[0], new uint[] { 0, 1, 255, 1, 128, 1, 255, 1, 128, 1, 100, 1 })]
    public async Task Read_ImpossibleTransform_ThrowsInvalidData(uint[] coefficients, uint[] references)
    {
        var header = new TiffDirectoryHeader(true, false, 0);
        var coefficientBytes = coefficients.Length == 0 ? [] : Pairs(true, coefficients);
        var referenceBytes = references.Length == 0 ? [] : Pairs(true, references);
        await Assert.That(() => TiffLumaChromaMatrix.Read(header, coefficientBytes, referenceBytes)).Throws<InvalidDataException>();
    }

    /// <summary>Makes a luma and chroma page of uncompressed samples with the given extra entries.</summary>
    /// <param name="others">The entries to set.</param>
    /// <returns>The file.</returns>
    private static byte[] LumaChromaPage(params TiffTestEntry[] others)
    {
        List<TiffTestEntry> changes = [Short(Photometric, LumaChroma), Short(SamplesPerPixel, ThreeSamples), Short(BitsPerSample, EightBits, EightBits, EightBits)];
        changes.AddRange(others);
        return With([.. changes]);
    }

    /// <summary>Encodes rationals from numerator and denominator pairs.</summary>
    /// <param name="littleEndian">Whether to write little-endian fields.</param>
    /// <param name="values">The numerator and denominator of each rational, in turn.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Pairs(bool littleEndian, params uint[] values)
    {
        var bytes = new byte[values.Length * sizeof(uint)];
        for (var index = 0; index < values.Length; index++)
        {
            var target = bytes.AsSpan(index * sizeof(uint));
            if (littleEndian)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(target, values[index]);
            }
            else
            {
                BinaryPrimitives.WriteUInt32BigEndian(target, values[index]);
            }
        }

        return bytes;
    }

    /// <summary>Makes a directory entry holding shorts.</summary>
    /// <param name="tag">The tag number.</param>
    /// <param name="values">The values.</param>
    /// <returns>The entry.</returns>
    private static TiffTestEntry Short(ushort tag, params ulong[] values) => TiffTestEntry.Short(tag, values);
}
