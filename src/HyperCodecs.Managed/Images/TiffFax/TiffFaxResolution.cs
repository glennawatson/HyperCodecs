// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.TiffFax;

/// <summary>Checks the paper widths and sampling densities defined by RFC 3949.</summary>
internal static class TiffFaxResolution
{
    /// <summary>The TIFF resolution unit for pixels per inch.</summary>
    internal const uint Inch = 2;

    /// <summary>The TIFF resolution unit for pixels per centimetre.</summary>
    private const uint Centimetre = 3;

    /// <summary>The 200 dpi width of a letter or A4 page.</summary>
    private const uint A4Standard = 1728;

    /// <summary>The 300 dpi width of a letter or A4 page.</summary>
    private const uint A4Medium = 2592;

    /// <summary>The 400 dpi width of a letter or A4 page.</summary>
    private const uint A4High = 3456;

    /// <summary>The 200 dpi width of a B4 page.</summary>
    private const uint B4Standard = 2048;

    /// <summary>The 300 dpi width of a B4 page.</summary>
    private const uint B4Medium = 3072;

    /// <summary>The 400 dpi width of a B4 page.</summary>
    private const uint B4High = 4096;

    /// <summary>The 200 dpi width of an A3 page.</summary>
    private const uint A3Standard = 2432;

    /// <summary>The 300 dpi width of an A3 page.</summary>
    private const uint A3Medium = 3648;

    /// <summary>The 400 dpi width of an A3 page.</summary>
    private const uint A3High = 4864;

    /// <summary>The imperial low vertical resolution.</summary>
    private const double LowDotsPerInch = 100;

    /// <summary>The metric fax equivalent of 100 dpi.</summary>
    private const double LowMetricDotsPerInch = 98;

    /// <summary>The imperial standard horizontal or fine vertical resolution.</summary>
    private const double StandardDotsPerInch = 200;

    /// <summary>The metric fax equivalent of the standard horizontal resolution.</summary>
    private const double StandardMetricHorizontalDotsPerInch = 204;

    /// <summary>The metric fax equivalent of the fine vertical resolution.</summary>
    private const double StandardMetricVerticalDotsPerInch = 196;

    /// <summary>The square-pixel medium resolution.</summary>
    private const double MediumDotsPerInch = 300;

    /// <summary>The imperial high resolution.</summary>
    private const double HighDotsPerInch = 400;

    /// <summary>The metric fax equivalent of the high horizontal resolution.</summary>
    private const double HighMetricHorizontalDotsPerInch = 408;

    /// <summary>The metric fax equivalent of the high vertical resolution.</summary>
    private const double HighMetricVerticalDotsPerInch = 391;

    /// <summary>The standard horizontal resolution in metric units.</summary>
    private const double StandardPixelsPerCentimetre = 80;

    /// <summary>The high horizontal resolution in metric units.</summary>
    private const double HighPixelsPerCentimetre = 160;

    /// <summary>The low vertical resolution in metric units.</summary>
    private const double LowRowsPerCentimetre = 38.5;

    /// <summary>The fine vertical resolution in metric units.</summary>
    private const double FineRowsPerCentimetre = 77;

    /// <summary>The high vertical resolution in metric units.</summary>
    private const double HighRowsPerCentimetre = 154;

    /// <summary>Checks a page's width against its declared unit and resolution.</summary>
    /// <param name="page">The page directory.</param>
    /// <param name="width">The number of pixels per row.</param>
    /// <param name="minimal">True if the page declares Profile S.</param>
    /// <exception cref="InvalidDataException">The width and resolution are not a supported combination.</exception>
    internal static void Validate(TiffFaxDirectory page, uint width, bool minimal)
    {
        var unit = page.ReadScalar(TiffFaxTag.ResolutionUnit, TiffFaxField.Short) ?? Inch;
        var horizontal = page.ReadResolution(TiffFaxTag.XResolution);
        var vertical = page.ReadResolution(TiffFaxTag.YResolution);
        var valid = unit switch
        {
            Inch => IsInchResolution(width, horizontal, vertical, minimal),
            Centimetre => !minimal && IsMetricResolution(width, horizontal, vertical),
            _ => false,
        };

        if (!valid)
        {
            throw new InvalidDataException("Invalid TIFF-FX page width or sampling resolution.");
        }
    }

    /// <summary>Checks whether the width and inch-based densities are valid for the selected profile.</summary>
    /// <param name="width">The number of pixels in a scanline.</param>
    /// <param name="horizontal">The number of samples per inch.</param>
    /// <param name="vertical">The number of scanlines per inch.</param>
    /// <param name="minimal">True to apply the additional Profile S limits.</param>
    /// <returns>True if the page can use the specified fax profile.</returns>
    internal static bool IsInchResolution(uint width, double horizontal, double vertical, bool minimal) =>
        minimal ? width == A4Standard && IsLowOrFine(horizontal, vertical) : IsInchResolution(width, horizontal, vertical);

    /// <summary>Tests the standard and fine resolutions shared by both profiles.</summary>
    /// <param name="horizontal">Samples per inch.</param>
    /// <param name="vertical">Scanlines per inch.</param>
    /// <returns>True when both resolutions are in the low or fine group.</returns>
    private static bool IsLowOrFine(double horizontal, double vertical) =>
        horizontal is StandardDotsPerInch or StandardMetricHorizontalDotsPerInch
        && vertical is LowDotsPerInch or LowMetricDotsPerInch or StandardDotsPerInch or StandardMetricVerticalDotsPerInch;

    /// <summary>Checks the inch-based density combinations in RFC 3949 section 4.2.1.</summary>
    /// <param name="width">The number of pixels in a scanline.</param>
    /// <param name="horizontal">Samples per inch.</param>
    /// <param name="vertical">Scanlines per inch.</param>
    /// <returns>True if the densities match the page width.</returns>
    private static bool IsInchResolution(uint width, double horizontal, double vertical) => width switch
    {
        A4Standard or B4Standard or A3Standard => IsStandardWidthResolution(horizontal, vertical),
        A4Medium or B4Medium or A3Medium => horizontal is MediumDotsPerInch && vertical is MediumDotsPerInch,
        A4High or B4High or A3High => IsHighResolution(horizontal, vertical),
        _ => false
    };

    /// <summary>Allows the extra fine mode at the standard horizontal resolution.</summary>
    /// <param name="horizontal">Samples per inch.</param>
    /// <param name="vertical">Scanlines per inch.</param>
    /// <returns>True if the densities use standard-width pages.</returns>
    private static bool IsStandardWidthResolution(double horizontal, double vertical) =>
        IsLowOrFine(horizontal, vertical)
        || (horizontal is StandardDotsPerInch or StandardMetricHorizontalDotsPerInch && vertical is HighMetricVerticalDotsPerInch);

    /// <summary>Checks the imperial and metric-equivalent high resolutions.</summary>
    /// <param name="horizontal">Samples per inch.</param>
    /// <param name="vertical">Scanlines per inch.</param>
    /// <returns>True if both densities are high resolution.</returns>
    private static bool IsHighResolution(double horizontal, double vertical) =>
        horizontal is HighDotsPerInch or HighMetricHorizontalDotsPerInch && vertical is HighDotsPerInch or HighMetricVerticalDotsPerInch;

    /// <summary>Checks the density combinations in metric units.</summary>
    /// <param name="width">The number of pixels in a scanline.</param>
    /// <param name="horizontal">Samples per centimetre.</param>
    /// <param name="vertical">Scanlines per centimetre.</param>
    /// <returns>True if the densities match the page width.</returns>
    private static bool IsMetricResolution(uint width, double horizontal, double vertical) => width switch
    {
        A4Standard or B4Standard or A3Standard => horizontal is StandardPixelsPerCentimetre
            && vertical is LowRowsPerCentimetre or FineRowsPerCentimetre or HighRowsPerCentimetre,
        A4High or B4High or A3High => horizontal is HighPixelsPerCentimetre && vertical is HighRowsPerCentimetre,
        _ => false
    };
}
