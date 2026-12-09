// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Images.Tiff;
using static HyperCodecs.Tests.TiffTestPage;

namespace HyperCodecs.Tests;

/// <summary>Checks the validation of the fields that describe JPEG-compressed TIFF pages.</summary>
public sealed class TiffJpegLayoutTests
{
    /// <summary>The Compression value of JPEG.</summary>
    private const uint Jpeg = 7;

    /// <summary>The photometric value of a palette image, which lies between the supported values.</summary>
    private const uint PaletteValue = 3;

    /// <summary>The photometric value of a transparency mask.</summary>
    private const uint MaskValue = 4;

    /// <summary>The photometric value of separated inks.</summary>
    private const uint SeparatedValue = 5;

    /// <summary>The FillOrder tag.</summary>
    private const ushort FillOrder = 266;

    /// <summary>The LumaChromaCoefficients tag.</summary>
    private const ushort Coefficients = 529;

    /// <summary>The LumaChromaSubsampling tag.</summary>
    private const ushort Subsampling = 530;

    /// <summary>The LumaChromaPositioning tag.</summary>
    private const ushort Positioning = 531;

    /// <summary>The ReferenceBlackWhite tag.</summary>
    private const ushort ReferenceBlackWhite = 532;

    /// <summary>The PhotometricInterpretation value of luma and chroma.</summary>
    private const uint LumaChroma = 6;

    /// <summary>The number of samples of a luma and chroma page.</summary>
    private const int TwoSamples = 2;

    /// <summary>The number of colour samples of a red, green, blue page.</summary>
    private const int ThreeSamples = 3;

    /// <summary>The number of bytes in one rational.</summary>
    private const int RationalBytes = 8;

    /// <summary>The denominator of the luma coefficients.</summary>
    private const uint Thousand = 1_000;

    /// <summary>The red luma coefficient in thousandths.</summary>
    private const uint RedCoefficient = 299;

    /// <summary>The green luma coefficient in thousandths.</summary>
    private const uint GreenCoefficient = 587;

    /// <summary>The blue luma coefficient in thousandths.</summary>
    private const uint BlueCoefficient = 114;

    /// <summary>The neutral chroma code.</summary>
    private const uint NeutralChroma = 128;

    /// <summary>A subsampling factor that the standard does not allow.</summary>
    private const uint BadFactor = 3;

    /// <summary>The number of reference codes.</summary>
    private const int ReferenceCount = 6;

    /// <summary>The luma and chroma subsampling factor of two.</summary>
    private const uint Half = 2;

    /// <summary>The luma and chroma subsampling factor of four.</summary>
    private const uint Quarter = 4;

    /// <summary>The PhotometricInterpretation value of a gray page where zero is white.</summary>
    private const ulong WhiteIsZero = 0;

    /// <summary>The PhotometricInterpretation value of a gray page where zero is black.</summary>
    private const ulong BlackIsZero = 1;

    /// <summary>The PhotometricInterpretation value of a red, green, blue page.</summary>
    private const ulong RedGreenBlueValue = 2;

    /// <summary>The PhotometricInterpretation value of a luma and chroma page.</summary>
    private const ulong LumaChromaValue = 6;

    /// <summary>The Predictor value of horizontal differencing.</summary>
    private const uint HorizontalDifferencing = 2;

    /// <summary>The PlanarConfiguration value of separate planes.</summary>
    private const uint SeparatePlanes = 2;

    /// <summary>The FillOrder value of least significant bit first.</summary>
    private const uint LeastSignificantFirst = 2;

    /// <summary>The bit depth of a 16-bit page.</summary>
    private const uint SixteenBits = 16;

    /// <summary>Checks that each photometric interpretation selects its colour, and that others are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadColor_PhotometricAndSampleCount_SelectsTheColour()
    {
        await Assert.That(TiffJpegLayout.ReadColor(BlackIsZero, 1)).IsEqualTo(JpegColor.Gray);
        await Assert.That(TiffJpegLayout.ReadColor(WhiteIsZero, 1)).IsEqualTo(JpegColor.WhiteIsZero);
        await Assert.That(TiffJpegLayout.ReadColor(RedGreenBlueValue, ThreeSamples)).IsEqualTo(JpegColor.RedGreenBlue);
        await Assert.That(TiffJpegLayout.ReadColor(LumaChromaValue, ThreeSamples)).IsEqualTo(JpegColor.LumaChroma);
        await Assert.That(static () => TiffJpegLayout.ReadColor(BlackIsZero, TwoSamples)).Throws<NotSupportedException>();
        await Assert.That(static () => TiffJpegLayout.ReadColor(WhiteIsZero, TwoSamples)).Throws<NotSupportedException>();
        await Assert.That(static () => TiffJpegLayout.ReadColor(RedGreenBlueValue, 1)).Throws<NotSupportedException>();
        await Assert.That(static () => TiffJpegLayout.ReadColor(LumaChromaValue, 1)).Throws<NotSupportedException>();
        await Assert.That(static () => TiffJpegLayout.ReadColor(Jpeg, 1)).Throws<NotSupportedException>();
        await Assert.That(static () => TiffJpegLayout.ReadColor(ulong.MaxValue, 1)).Throws<NotSupportedException>();
        await Assert.That(static () => TiffJpegLayout.ReadColor(Jpeg + 1, 1)).Throws<NotSupportedException>();
        await Assert.That(static () => TiffJpegLayout.ReadColor(PaletteValue, 1)).Throws<NotSupportedException>();
        await Assert.That(static () => TiffJpegLayout.ReadColor(MaskValue, 1)).Throws<NotSupportedException>();
        await Assert.That(static () => TiffJpegLayout.ReadColor(SeparatedValue, 1)).Throws<NotSupportedException>();
    }

    /// <summary>Checks that the allowed subsampling factors are accepted and others are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ValidateSampling_Factors_AreCheckedIndependently()
    {
        await Assert.That(TiffJpegLayout.ValidateSampling(1, 1)).IsEqualTo(new(1, 1));
        await Assert.That(TiffJpegLayout.ValidateSampling(Half, Half)).IsEqualTo(new((int)Half, (int)Half));
        await Assert.That(TiffJpegLayout.ValidateSampling(Quarter, 1)).IsEqualTo(new((int)Quarter, 1));
        await Assert.That(static () => TiffJpegLayout.ValidateSampling(BadFactor, 1)).Throws<InvalidDataException>();
        await Assert.That(static () => TiffJpegLayout.ValidateSampling(1, BadFactor)).Throws<InvalidDataException>();
        await Assert.That(static () => TiffJpegLayout.ValidateSampling(0, 1)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that the default colour conversion is accepted, with or without its optional fields.</summary>
    /// <param name="littleEndian">Whether the file is little-endian.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task CheckLumaChroma_DefaultConversion_IsAccepted(bool littleEndian)
    {
        var header = new TiffDirectoryHeader(littleEndian, false, 0);
        TiffJpegLayout.CheckLumaChroma(header, 1, [], []);
        var coefficients = Rationals(littleEndian, Thousand, RedCoefficient, GreenCoefficient, BlueCoefficient);
        var references = Rationals(littleEndian, 1, 0, byte.MaxValue, NeutralChroma, byte.MaxValue, NeutralChroma, byte.MaxValue);
        TiffJpegLayout.CheckLumaChroma(header, 1, coefficients, references);
        await Assert.That(header.LittleEndian).IsEqualTo(littleEndian);
    }

    /// <summary>Checks that a conversion other than centred, full-range Rec. 601 is refused as unsupported.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CheckLumaChroma_OtherConversion_ThrowsNotSupported()
    {
        var header = new TiffDirectoryHeader(true, false, 0);
        var coefficients = Rationals(true, Thousand, RedCoefficient, GreenCoefficient, BlueCoefficient);
        var references = Rationals(true, 1, 0, byte.MaxValue, NeutralChroma, byte.MaxValue, NeutralChroma, byte.MaxValue);
        var otherCoefficients = Rationals(true, Thousand, GreenCoefficient, RedCoefficient, BlueCoefficient);
        var otherReferences = Rationals(true, 1, 0, byte.MaxValue, NeutralChroma, byte.MaxValue, NeutralChroma, NeutralChroma);
        await Assert.That(() => TiffJpegLayout.CheckLumaChroma(header, Half, coefficients, references)).Throws<NotSupportedException>();
        await Assert.That(() => TiffJpegLayout.CheckLumaChroma(header, 1, otherCoefficients, references)).Throws<NotSupportedException>();
        await Assert.That(() => TiffJpegLayout.CheckLumaChroma(header, 1, coefficients, otherReferences)).Throws<NotSupportedException>();
    }

    /// <summary>Checks that rational fields with the wrong length or a zero denominator are refused as invalid.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CheckLumaChroma_MalformedRationals_ThrowsInvalidData()
    {
        var header = new TiffDirectoryHeader(true, false, 0);
        var zero = new byte[ReferenceCount * RationalBytes];
        await Assert.That(() => TiffJpegLayout.CheckLumaChroma(header, 1, new byte[RationalBytes], [])).Throws<InvalidDataException>();
        await Assert.That(() => TiffJpegLayout.CheckLumaChroma(header, 1, [], zero)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that pages whose sample layout JPEG cannot carry are refused as unsupported.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_JpegPageWithOtherSamples_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        byte[][] files =
        [
            With(Short(CompressionTag, Jpeg), Short(BitsPerSample, SixteenBits)),
            With(Short(CompressionTag, Jpeg), Short(Predictor, HorizontalDifferencing)),
            With(Short(CompressionTag, Jpeg), Short(FillOrder, LeastSignificantFirst)),
            PlanarJpegPage(),
            With(Short(CompressionTag, Jpeg), Short(Photometric, Separated), Short(SamplesPerPixel, TwoSamples + TwoSamples), Short(BitsPerSample, EightBits, EightBits, EightBits, EightBits)),
            LumaChromaPage(Short(Positioning, Half)),
        ];
        foreach (var file in files)
        {
            await Assert.That(() => TiffImages.Decode(file, 0, new byte[OutputBytes], cancellationToken)).Throws<NotSupportedException>();
        }
    }

    /// <summary>Checks that luma and chroma pages with malformed subsampling are refused as invalid.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_JpegPageWithBadSubsampling_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        byte[][] files =
        [
            LumaChromaPage(Short(Subsampling, 1, 1, 1)),
            LumaChromaPage(Short(Subsampling, BadFactor, 1)),
            LumaChromaPage(new TiffTestEntry(Coefficients, TiffTestEntry.RationalType, [1, 1])),
            LumaChromaPage(new TiffTestEntry(ReferenceBlackWhite, TiffTestEntry.RationalType, [1, 0, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1])),
        ];
        foreach (var file in files)
        {
            await Assert.That(() => TiffImages.Decode(file, 0, new byte[OutputBytes], cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Makes a red, green, blue JPEG page that stores each sample in its own strip.</summary>
    /// <returns>The file.</returns>
    private static byte[] PlanarJpegPage() =>
        With([Short(CompressionTag, Jpeg), Short(SamplesPerPixel, ThreeSamples), Short(BitsPerSample, EightBits, EightBits, EightBits), Short(Photometric, RedGreenBlue), .. PlaneEntries()]);

    /// <summary>Makes a luma and chroma JPEG page with the given extra entries.</summary>
    /// <param name="others">The entries to set.</param>
    /// <returns>The file.</returns>
    private static byte[] LumaChromaPage(params TiffTestEntry[] others)
    {
        List<TiffTestEntry> changes =
        [
            Short(CompressionTag, Jpeg),
            Short(Photometric, LumaChroma),
            Short(SamplesPerPixel, ThreeSamples),
            Short(BitsPerSample, EightBits, EightBits, EightBits),
        ];
        changes.AddRange(others);
        return With([.. changes]);
    }

    /// <summary>Encodes rationals that share a denominator, followed by whole numbers.</summary>
    /// <param name="littleEndian">Whether to write little-endian fields.</param>
    /// <param name="denominator">The shared denominator.</param>
    /// <param name="numerators">The numerators.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Rationals(bool littleEndian, uint denominator, params uint[] numerators)
    {
        var bytes = new byte[numerators.Length * RationalBytes];
        for (var index = 0; index < numerators.Length; index++)
        {
            var offset = index * RationalBytes;
            if (littleEndian)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset), numerators[index]);
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset + sizeof(uint)), denominator);
            }
            else
            {
                BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(offset), numerators[index]);
                BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(offset + sizeof(uint)), denominator);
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
