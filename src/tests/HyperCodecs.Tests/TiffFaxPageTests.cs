// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks that the fields of a TIFF-FX page are validated before any strip is decoded.</summary>
public sealed class TiffFaxPageTests
{
    /// <summary>The FaxProfile value of the minimal profile.</summary>
    private const byte MinimalProfile = 1;

    /// <summary>The Compression value of Group 3.</summary>
    private const uint Group3 = 3;

    /// <summary>The variant of a minimal-profile page that meets the profile.</summary>
    private const int Valid = 0;

    /// <summary>The variant that is big-endian.</summary>
    private const int BigEndian = 1;

    /// <summary>The variant that uses two-dimensional coding.</summary>
    private const int TwoDimensional = 2;

    /// <summary>The variant that has two strips.</summary>
    private const int TwoStrips = 3;

    /// <summary>The variant that stores its bits most significant first.</summary>
    private const int MostSignificantFirst = 4;

    /// <summary>The variant that stores black as zero.</summary>
    private const int Inverted = 5;

    /// <summary>The FillOrder value that stores the first bit in the high position.</summary>
    private const uint MostSignificantOrder = 1;

    /// <summary>The FillOrder value that stores the first bit in the low position.</summary>
    private const uint LeastSignificantOrder = 2;

    /// <summary>The number of rows in the page with two strips.</summary>
    private const uint TwoRows = 2;

    /// <summary>The bytes of the strip that the test pages carry.</summary>
    private const uint StripLength = 4;

    /// <summary>Checks that a field with a value outside what a fax page allows is refused.</summary>
    /// <param name="tag">The tag to change.</param>
    /// <param name="type">The TIFF type to write.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(TiffFaxTestPage.ImageLength, TiffTestEntry.LongType, 0U)]
    [Arguments(TiffFaxTestPage.ImageLength, TiffTestEntry.LongType, uint.MaxValue)]
    [Arguments(TiffFaxTestPage.ProfileType, TiffTestEntry.LongType, 2U)]
    [Arguments(TiffFaxTestPage.ProfileType, TiffTestEntry.ShortType, 1U)]
    [Arguments(TiffFaxTestPage.BitsPerSample, TiffTestEntry.ShortType, 8U)]
    [Arguments(TiffFaxTestPage.SamplesPerPixel, TiffTestEntry.ShortType, 3U)]
    [Arguments(TiffFaxTestPage.Photometric, TiffTestEntry.ShortType, 2U)]
    [Arguments(TiffFaxTestPage.FillOrder, TiffTestEntry.ShortType, 3U)]
    [Arguments(TiffFaxTestPage.NewSubfileType, TiffTestEntry.LongType, 0U)]
    [Arguments(TiffFaxTestPage.Predictor, TiffTestEntry.ShortType, 2U)]
    [Arguments(TiffFaxTestPage.SampleFormat, TiffTestEntry.ShortType, 2U)]
    [Arguments(TiffFaxTestPage.TileOffsets, TiffTestEntry.LongType, 8U)]
    [Arguments(TiffFaxTestPage.ExtraSamples, TiffTestEntry.ShortType, 1U)]
    [Arguments(TiffFaxTestPage.CodingMethods, TiffTestEntry.LongType, 2U)]
    [Arguments(TiffFaxTestPage.RowsPerStrip, TiffTestEntry.LongType, 0U)]
    [Arguments(TiffFaxTestPage.StripByteCounts, TiffTestEntry.LongType, 0U)]
    [Arguments(TiffFaxTestPage.Compression, TiffTestEntry.ShortType, Group3)]
    [Arguments(TiffFaxTestPage.Compression, TiffTestEntry.ShortType, 5U)]
    [Arguments(TiffFaxTestPage.T6Options, TiffTestEntry.LongType, 1U)]
    public async Task GetSize_FieldOutsideWhatAFaxPageAllows_ThrowsInvalidData(ushort tag, ushort type, uint value, CancellationToken cancellationToken)
    {
        var file = TiffFaxTestPage.Make(entries => entries[tag] = new(tag, type, [value]));
        await Assert.That(() => TiffFaxImages.GetSize(file, 0, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that an optional field that is valid, or a different coding that the page declares, is accepted.</summary>
    /// <param name="tag">The tag to change.</param>
    /// <param name="type">The TIFF type to write.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(TiffFaxTestPage.ProfileType, TiffTestEntry.LongType, 0U)]
    [Arguments(TiffFaxTestPage.ProfileType, TiffTestEntry.LongType, 1U)]
    [Arguments(TiffFaxTestPage.CodingMethods, TiffTestEntry.LongType, 8U)]
    [Arguments(TiffFaxTestPage.CodingMethods, TiffTestEntry.LongType, 1U)]
    [Arguments(TiffFaxTestPage.FillOrder, TiffTestEntry.ShortType, 2U)]
    [Arguments(TiffFaxTestPage.Photometric, TiffTestEntry.ShortType, 1U)]
    public async Task GetSize_ValidOptionalField_ReturnsTheSize(ushort tag, ushort type, uint value, CancellationToken cancellationToken)
    {
        var file = TiffFaxTestPage.Make(entries => entries[tag] = new(tag, type, [value]));
        await Assert.That(TiffFaxImages.GetSize(file, 0, cancellationToken)).IsEqualTo(new(TiffFaxTestPage.StandardWidth, 1));
    }

    /// <summary>Checks that the optional rows-per-strip tag defaults to a single strip.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_NoRowsPerStrip_UsesOneStrip(CancellationToken cancellationToken)
    {
        var file = TiffFaxTestPage.Make(static entries => entries.Remove(TiffFaxTestPage.RowsPerStrip));
        await Assert.That(TiffFaxImages.GetSize(file, 0, cancellationToken)).IsEqualTo(new(TiffFaxTestPage.StandardWidth, 1));
    }

    /// <summary>Checks that a Group 3 page is classified by its T4Options.</summary>
    /// <param name="options">The T4Options value.</param>
    /// <param name="valid">Whether the page is accepted.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0U, true)]
    [Arguments(1U, true)]
    [Arguments(2U, false)]
    public async Task GetSize_GroupThreeOptions_AcceptsOnlyCompressedCoding(uint options, bool valid, CancellationToken cancellationToken)
    {
        var file = TiffFaxTestPage.Make(entries =>
        {
            entries[TiffFaxTestPage.Compression] = TiffTestEntry.Short(TiffFaxTestPage.Compression, Group3);
            entries[TiffFaxTestPage.T4Options] = TiffTestEntry.Long(TiffFaxTestPage.T4Options, options);
        });
        if (valid)
        {
            await Assert.That(TiffFaxImages.GetSize(file, 0, cancellationToken)).IsEqualTo(new(TiffFaxTestPage.StandardWidth, 1));
        }
        else
        {
            await Assert.That(() => TiffFaxImages.GetSize(file, 0, cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Checks that a page number with an unknown total is accepted and one beyond the total is refused.</summary>
    /// <param name="number">The page number.</param>
    /// <param name="total">The total number of pages, or zero when unknown.</param>
    /// <param name="valid">Whether the page is accepted.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(5U, 0U, true)]
    [Arguments(0U, 1U, true)]
    [Arguments(1U, 1U, false)]
    public async Task GetSize_PageNumberAgainstTotal_AcceptsOnlyPagesInRange(uint number, uint total, bool valid, CancellationToken cancellationToken)
    {
        var file = TiffFaxTestPage.Make(entries => entries[TiffFaxTestPage.PageNumber] = TiffTestEntry.Short(TiffFaxTestPage.PageNumber, number, total));
        if (valid)
        {
            await Assert.That(TiffFaxImages.GetSize(file, 0, cancellationToken)).IsEqualTo(new(TiffFaxTestPage.StandardWidth, 1));
        }
        else
        {
            await Assert.That(() => TiffFaxImages.GetSize(file, 0, cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Checks that a resolution with a zero numerator or denominator is refused.</summary>
    /// <param name="numerator">The numerator.</param>
    /// <param name="denominator">The denominator.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0U, 1U)]
    [Arguments(1U, 0U)]
    public async Task GetSize_ZeroInResolution_ThrowsInvalidData(uint numerator, uint denominator, CancellationToken cancellationToken)
    {
        var file = TiffFaxTestPage.Make(entries => entries[TiffFaxTestPage.XResolution] = TiffTestEntry.Rational(TiffFaxTestPage.XResolution, numerator, denominator));
        await Assert.That(() => TiffFaxImages.GetSize(file, 0, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a page that declares the minimal profile is held to its extra limits.</summary>
    /// <param name="variant">Which requirement of the profile the page breaks.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Valid)]
    [Arguments(BigEndian)]
    [Arguments(TwoDimensional)]
    [Arguments(TwoStrips)]
    [Arguments(MostSignificantFirst)]
    [Arguments(Inverted)]
    public async Task GetSize_MinimalProfile_RequiresItsLayout(int variant, CancellationToken cancellationToken)
    {
        var file = MinimalPage(variant);
        if (variant == Valid)
        {
            await Assert.That(TiffFaxImages.GetSize(file, 0, cancellationToken).Width).IsEqualTo(TiffFaxTestPage.StandardWidth);
        }
        else
        {
            await Assert.That(() => TiffFaxImages.GetSize(file, 0, cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Checks that a file whose first directory offset is zero has no pages.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPageCount_NoFirstDirectory_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        byte[] file = [0x49, 0x49, 0x2a, 0x00, 0x00, 0x00, 0x00, 0x00];
        await Assert.That(() => TiffFaxImages.GetPageCount(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Makes a page that declares the minimal profile.</summary>
    /// <param name="variant">Which requirement of the profile to break.</param>
    /// <returns>The file.</returns>
    private static byte[] MinimalPage(int variant) => TiffFaxTestPage.Make(
        variant != BigEndian,
        entries =>
        {
            entries[TiffFaxTestPage.Compression] = TiffTestEntry.Short(TiffFaxTestPage.Compression, Group3);
            entries[TiffFaxTestPage.T4Options] = TiffTestEntry.Long(TiffFaxTestPage.T4Options, variant == TwoDimensional ? 1U : 0U);
            entries[TiffFaxTestPage.FillOrder] = TiffTestEntry.Short(TiffFaxTestPage.FillOrder, variant == MostSignificantFirst ? MostSignificantOrder : LeastSignificantOrder);
            entries[TiffFaxTestPage.Photometric] = TiffTestEntry.Short(TiffFaxTestPage.Photometric, variant == Inverted ? 1U : 0U);
            entries[TiffFaxTestPage.FaxProfile] = TiffTestEntry.Byte(TiffFaxTestPage.FaxProfile, MinimalProfile);
            _ = entries.Remove(TiffFaxTestPage.T6Options);
            if (variant == TwoStrips)
            {
                entries[TiffFaxTestPage.ImageLength] = TiffTestEntry.Long(TiffFaxTestPage.ImageLength, TwoRows);
                entries[TiffFaxTestPage.StripOffsets] = TiffTestEntry.Long(TiffFaxTestPage.StripOffsets, TiffTestFile.DataOffset, TiffTestFile.DataOffset);
                entries[TiffFaxTestPage.StripByteCounts] = TiffTestEntry.Long(TiffFaxTestPage.StripByteCounts, StripLength, StripLength);
            }
        });
}
