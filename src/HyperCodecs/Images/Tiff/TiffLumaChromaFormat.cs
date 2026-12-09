// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>The sample placement and color conversion for TIFF 6.0 Section 21.</summary>
/// <param name="Sampling">The luma width and height of one chroma sample unit.</param>
/// <param name="Centered">Whether chroma is centered rather than cosited.</param>
/// <param name="Matrix">The luma-chroma coding ranges and color weights.</param>
internal readonly record struct TiffLumaChromaFormat(ImageSize Sampling, bool Centered, TiffLumaChromaMatrix Matrix)
{
    /// <summary>The TIFF default subsampling on both axes.</summary>
    internal const int DefaultSampling = 2;

    /// <summary>The tag value for cosited chroma.</summary>
    private const uint Cosited = 2;

    /// <summary>Reads the settings for non-JPEG luma-chroma.</summary>
    /// <param name="fields">The selected directory.</param>
    /// <param name="samples">The page's component layout.</param>
    /// <param name="geometry">The strip or tile grid.</param>
    /// <returns>The validated settings shared by all segments.</returns>
    /// <exception cref="InvalidDataException">The sample placement or strip grid is inconsistent.</exception>
    /// <exception cref="NotSupportedException">The component representation or predictor is not supported.</exception>
    internal static TiffLumaChromaFormat Read(TiffPageFields fields, TiffSampleLayout samples, TiffGeometry geometry)
    {
        var sampling = ReadSampling(fields.Integers(TiffTag.LumaChromaSubsampling));
        if (samples.Bits != TiffSampleLayout.ByteBits || samples.Samples != TiffRedGreenBlue8.Components || samples.Format != TiffSampleLayout.UnsignedInteger)
        {
            throw new NotSupportedException("TIFF YCbCr requires three unsigned eight-bit components.");
        }

        var centered = ValidatePlacement(sampling, fields.Scalar(TiffTag.LumaChromaPositioning, 1), geometry, samples.Planar, samples.HorizontalPredictor);
        return new(sampling, centered, TiffLumaChromaMatrix.Read(
            fields.Header,
            fields.RawValues(TiffTag.LumaChromaCoefficients, TiffFieldType.Rational),
            fields.RawValues(TiffTag.ReferenceBlackWhite, TiffFieldType.Rational)));
    }

    /// <summary>Rounds a luma extent up to the number of chroma samples.</summary>
    /// <param name="size">The width or height of the luma grid.</param>
    /// <param name="factor">The chroma spacing in luma pixels.</param>
    /// <returns>The corresponding chroma extent.</returns>
    internal static int ChromaLength(int size, int factor) => ((size - 1) / factor) + 1;

    /// <summary>Measures the compact chroma grid for a page.</summary>
    /// <param name="size">The visible luma dimensions.</param>
    /// <param name="sampling">The chroma spacing in luma pixels.</param>
    /// <returns>The dimensions of either compact component plane.</returns>
    internal static ImageSize ChromaSize(ImageSize size, ImageSize sampling) =>
        new(ChromaLength(size.Width, sampling.Width), ChromaLength(size.Height, sampling.Height));

    /// <summary>Checks the segment alignment and returns the positioning phase from Section 21.</summary>
    /// <param name="sampling">The size of a sampling unit.</param>
    /// <param name="positioning">The YCbCrPositioning directory value.</param>
    /// <param name="geometry">The segment placement.</param>
    /// <param name="planar">Whether channels are stored separately.</param>
    /// <param name="predictor">Whether the stored values are differenced.</param>
    /// <returns>Whether the chroma positions are centered.</returns>
    /// <exception cref="InvalidDataException">The segment grid or positioning is invalid.</exception>
    /// <exception cref="NotSupportedException">The predictor is not defined for the sample layout.</exception>
    internal static bool ValidatePlacement(ImageSize sampling, ulong positioning, TiffGeometry geometry, bool planar, bool predictor)
    {
        if (positioning is not (1 or Cosited)
            || (geometry.Down > 1 && geometry.Height % sampling.Height != 0)
            || (geometry.Across > 1 && geometry.Width % sampling.Width != 0))
        {
            throw new InvalidDataException("The TIFF chroma positioning or segment alignment is invalid.");
        }

        if (!planar && predictor && sampling != new ImageSize(1, 1))
        {
            throw new NotSupportedException("TIFF horizontal prediction is not defined for subsampled chunky YCbCr.");
        }

        return positioning == 1;
    }

    /// <summary>Validates the horizontal and vertical chroma factors.</summary>
    /// <param name="width">The horizontal sample spacing.</param>
    /// <param name="height">The vertical sample spacing.</param>
    /// <returns>The sampling-unit dimensions.</returns>
    /// <exception cref="InvalidDataException">The sampling is not defined by Section 21.</exception>
    internal static ImageSize ReadSampling(ulong width, ulong height) =>
        IsSampling(width) && IsSampling(height) && height <= width
            ? new((int)width, (int)height)
            : throw new InvalidDataException("Invalid TIFF YCbCr subsampling factors.");

    /// <summary>Reads the chroma sampling factors specified in TIFF 6.0 Section 21.</summary>
    /// <param name="field">The two subsampling values, or the absent field.</param>
    /// <returns>The horizontal and vertical subsampling factors.</returns>
    /// <exception cref="InvalidDataException">The factor pair has the wrong shape or values.</exception>
    private static ImageSize ReadSampling(TiffIntegerField field)
    {
        if (field.Count == 0)
        {
            return new(DefaultSampling, DefaultSampling);
        }

        const int Factors = 2;
        if (field.Count != Factors)
        {
            throw new InvalidDataException("TIFF YCbCrSubSampling requires two factors.");
        }

        return ReadSampling(field.Get(0), field.Get(1));
    }

    /// <summary>Recognizes the permitted chroma factors.</summary>
    /// <param name="factor">The distance between successive chroma samples.</param>
    /// <returns>Whether the factor is permitted.</returns>
    private static bool IsSampling(ulong factor)
    {
        const int QuarterSampling = 4;
        return factor is 1 or DefaultSampling or QuarterSampling;
    }
}
