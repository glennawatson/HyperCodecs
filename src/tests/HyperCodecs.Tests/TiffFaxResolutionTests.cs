// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.TiffFax;

namespace HyperCodecs.Tests;

/// <summary>Checks the page widths and sampling densities that RFC 3949 allows.</summary>
public sealed class TiffFaxResolutionTests
{
    /// <summary>The resolution unit for centimetres.</summary>
    private const uint Centimetre = 3;

    /// <summary>The resolution unit for no absolute unit.</summary>
    private const uint NoUnit = 1;

    /// <summary>The width of a page that is none of the standard page widths.</summary>
    private const uint UnknownWidth = 1000;

    /// <summary>The imperial low vertical density.</summary>
    private const double Low = 100;

    /// <summary>The metric equivalent of the low vertical density.</summary>
    private const double LowMetric = 98;

    /// <summary>The imperial standard horizontal and fine vertical density.</summary>
    private const double Standard = 200;

    /// <summary>The metric equivalent of the standard horizontal density.</summary>
    private const double StandardHorizontalMetric = 204;

    /// <summary>The metric equivalent of the fine vertical density.</summary>
    private const double FineVerticalMetric = 196;

    /// <summary>The medium density in both directions.</summary>
    private const double Medium = 300;

    /// <summary>The imperial high density.</summary>
    private const double High = 400;

    /// <summary>The metric equivalent of the high horizontal density.</summary>
    private const double HighHorizontalMetric = 408;

    /// <summary>The metric equivalent of the high vertical density.</summary>
    private const double HighVerticalMetric = 391;

    /// <summary>A density that no page uses.</summary>
    private const double Unused = 404;

    /// <summary>The standard horizontal density per centimetre.</summary>
    private const double StandardPerCentimetre = 80;

    /// <summary>The high horizontal density per centimetre.</summary>
    private const double HighPerCentimetre = 160;

    /// <summary>The low vertical density per centimetre.</summary>
    private const double LowPerCentimetre = 38.5;

    /// <summary>The fine vertical density per centimetre.</summary>
    private const double FinePerCentimetre = 77;

    /// <summary>The high vertical density per centimetre.</summary>
    private const double HighVerticalPerCentimetre = 154;

    /// <summary>A density per centimetre that no page uses.</summary>
    private const double UnusedPerCentimetre = 100;

    /// <summary>The denominator that makes half densities exact.</summary>
    private const uint Halves = 2;

    /// <summary>The widths of the 200 dpi pages.</summary>
    private static readonly uint[] StandardWidths = [1728, 2048, 2432];

    /// <summary>The widths of the 300 dpi pages.</summary>
    private static readonly uint[] MediumWidths = [2592, 3072, 3648];

    /// <summary>The widths of the 400 dpi pages.</summary>
    private static readonly uint[] HighWidths = [3456, 4096, 4864];

    /// <summary>Every page width.</summary>
    private static readonly uint[] PageWidths = [.. StandardWidths, .. MediumWidths, .. HighWidths];

    /// <summary>Every page width, the widths either side of each, and one that is not near a page width.</summary>
    private static readonly uint[] AllWidths = [.. PageWidths, .. PageWidths.Select(static width => width - 1), .. PageWidths.Select(static width => width + 1), UnknownWidth];

    /// <summary>The densities per inch that the tests try in either direction.</summary>
    private static readonly double[] InchDensities =
        [Low, LowMetric, FineVerticalMetric, Standard, StandardHorizontalMetric, Medium, HighVerticalMetric, High, HighHorizontalMetric, Unused];

    /// <summary>The densities per centimetre that the tests try in either direction.</summary>
    private static readonly double[] MetricDensities =
        [LowPerCentimetre, FinePerCentimetre, StandardPerCentimetre, HighVerticalPerCentimetre, HighPerCentimetre, UnusedPerCentimetre];

    /// <summary>The densities of the standard width pages, in the order horizontal then vertical.</summary>
    private static readonly Allowed StandardInch = new([Standard, StandardHorizontalMetric], [Low, LowMetric, Standard, FineVerticalMetric, HighVerticalMetric]);

    /// <summary>The densities of the medium width pages, in the order horizontal then vertical.</summary>
    private static readonly Allowed MediumInch = new([Medium], [Medium]);

    /// <summary>The densities of the high width pages, in the order horizontal then vertical.</summary>
    private static readonly Allowed HighInch = new([High, HighHorizontalMetric], [High, HighVerticalMetric]);

    /// <summary>The densities that the minimal profile allows, in the order horizontal then vertical.</summary>
    private static readonly Allowed MinimalInch = new([Standard, StandardHorizontalMetric], [Low, LowMetric, Standard, FineVerticalMetric]);

    /// <summary>The metric densities of the standard width pages, in the order horizontal then vertical.</summary>
    private static readonly Allowed StandardMetric = new([StandardPerCentimetre], [LowPerCentimetre, FinePerCentimetre, HighVerticalPerCentimetre]);

    /// <summary>The metric densities of the high width pages, in the order horizontal then vertical.</summary>
    private static readonly Allowed HighMetric = new([HighPerCentimetre], [HighVerticalPerCentimetre]);

    /// <summary>Checks every combination of page width and density against the table in RFC 3949 section 4.2.1.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task IsInchResolution_EveryCombination_MatchesTheSpecificationTable()
    {
        foreach (var width in AllWidths)
        {
            foreach (var horizontal in InchDensities)
            {
                foreach (var vertical in InchDensities)
                {
                    await Assert.That(TiffFaxResolution.IsInchResolution(width, horizontal, vertical, false)).IsEqualTo(InchRule(width).Permits(horizontal, vertical));
                    var minimal = width == TiffFaxTestPage.StandardWidth && MinimalInch.Permits(horizontal, vertical);
                    await Assert.That(TiffFaxResolution.IsInchResolution(width, horizontal, vertical, true)).IsEqualTo(minimal);
                }
            }
        }
    }

    /// <summary>Checks every combination of page width and metric density through page validation.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Validate_EveryMetricCombination_MatchesTheSpecificationTable(CancellationToken cancellationToken)
    {
        foreach (var width in AllWidths)
        {
            foreach (var horizontal in MetricDensities)
            {
                foreach (var vertical in MetricDensities)
                {
                    var file = Page(width, horizontal, vertical, Centimetre, null);
                    await Assert.That(IsAccepted(file, cancellationToken)).IsEqualTo(MetricRule(width).Permits(horizontal, vertical));
                }
            }
        }
    }

    /// <summary>Checks that a metric page is refused by the minimal profile and that an unknown unit is refused.</summary>
    /// <param name="unit">The resolution unit.</param>
    /// <param name="profile">The declared profile, or zero for none.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Centimetre, (byte)1)]
    [Arguments(NoUnit, (byte)0)]
    public async Task Validate_UnitNotAllowedForTheProfile_ThrowsInvalidData(uint unit, byte profile, CancellationToken cancellationToken)
    {
        var file = Page(TiffFaxTestPage.StandardWidth, StandardPerCentimetre, FinePerCentimetre, unit, profile == 0 ? null : profile);
        await Assert.That(() => TiffFaxImages.GetSize(file, 0, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Gets the inch-based densities that the standard allows for a page width.</summary>
    /// <param name="width">The page width.</param>
    /// <returns>The allowed densities.</returns>
    private static Allowed InchRule(uint width) => width switch
    {
        _ when StandardWidths.Contains(width) => StandardInch,
        _ when MediumWidths.Contains(width) => MediumInch,
        _ when HighWidths.Contains(width) => HighInch,
        _ => Allowed.None,
    };

    /// <summary>Gets the metric densities that the standard allows for a page width.</summary>
    /// <param name="width">The page width.</param>
    /// <returns>The allowed densities.</returns>
    private static Allowed MetricRule(uint width) => width switch
    {
        _ when StandardWidths.Contains(width) => StandardMetric,
        _ when HighWidths.Contains(width) => HighMetric,
        _ => Allowed.None,
    };

    /// <summary>Makes a page with the given geometry and density.</summary>
    /// <param name="width">The page width.</param>
    /// <param name="horizontal">The samples per unit.</param>
    /// <param name="vertical">The lines per unit.</param>
    /// <param name="unit">The resolution unit.</param>
    /// <param name="profile">The declared profile, or null.</param>
    /// <returns>The file.</returns>
    private static byte[] Page(uint width, double horizontal, double vertical, uint unit, byte? profile) => TiffFaxTestPage.Make(entries =>
    {
        entries[TiffFaxTestPage.ImageWidth] = TiffTestEntry.Long(TiffFaxTestPage.ImageWidth, width);
        entries[TiffFaxTestPage.ResolutionUnit] = TiffTestEntry.Short(TiffFaxTestPage.ResolutionUnit, unit);
        entries[TiffFaxTestPage.XResolution] = Rational(TiffFaxTestPage.XResolution, horizontal);
        entries[TiffFaxTestPage.YResolution] = Rational(TiffFaxTestPage.YResolution, vertical);
        if (profile is { } declared)
        {
            entries[TiffFaxTestPage.FaxProfile] = TiffTestEntry.Byte(TiffFaxTestPage.FaxProfile, declared);
        }
    });

    /// <summary>Makes a rational with a denominator of two, so that half densities are exact.</summary>
    /// <param name="tag">The tag number.</param>
    /// <param name="value">The density.</param>
    /// <returns>The entry.</returns>
    private static TiffTestEntry Rational(ushort tag, double value) => TiffTestEntry.Rational(tag, (uint)(value * Halves), Halves);

    /// <summary>Tells whether page validation accepts a file.</summary>
    /// <param name="file">The file.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>Whether the file was accepted.</returns>
    private static bool IsAccepted(byte[] file, CancellationToken cancellationToken)
    {
        try
        {
            _ = TiffFaxImages.GetSize(file, 0, cancellationToken);
            return true;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    /// <summary>The densities that a family of page widths permits.</summary>
    /// <param name="Horizontal">The permitted horizontal densities.</param>
    /// <param name="Vertical">The permitted vertical densities.</param>
    private sealed record Allowed(double[] Horizontal, double[] Vertical)
    {
        /// <summary>Gets the densities of a width that no page uses, which permits none.</summary>
        internal static Allowed None { get; } = new([], []);

        /// <summary>Tells whether both densities are permitted.</summary>
        /// <param name="horizontal">The horizontal density.</param>
        /// <param name="vertical">The vertical density.</param>
        /// <returns>Whether the pair is permitted.</returns>
        internal bool Permits(double horizontal, double vertical) => Horizontal.Contains(horizontal) && Vertical.Contains(vertical);
    }
}
