// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Images.Tiff;

/// <summary>The TIFF-level component interpretation and default tables for JPEG segments.</summary>
/// <param name="color">The color interpretation, independent of the JPEG component IDs and APP markers.</param>
/// <param name="sampling">The required horizontal and vertical JPEG luma sampling factors.</param>
/// <param name="tables">The optional shared tables-only datastream.</param>
internal readonly ref struct TiffJpegLayout(JpegColor color, ImageSize sampling, ReadOnlySpan<byte> tables)
{
    /// <summary>The Rec. 601 red coefficient in thousandths.</summary>
    private const uint RedNumerator = 299;

    /// <summary>The Rec. 601 green coefficient in thousandths.</summary>
    private const uint GreenNumerator = 587;

    /// <summary>The Rec. 601 blue coefficient in thousandths.</summary>
    private const uint BlueNumerator = 114;

    /// <summary>The centre of the encoded byte range for chroma.</summary>
    private const uint NeutralChroma = 128;

    /// <summary>Gets the authoritative TIFF color interpretation.</summary>
    internal JpegColor Color { get; } = color;

    /// <summary>Gets the sampling factor of the first component.</summary>
    internal ImageSize Sampling { get; } = sampling;

    /// <summary>Gets the optional global JPEG table datastream.</summary>
    internal ReadOnlySpan<byte> Tables { get; } = tables;

    /// <summary>Gets the expected frame's component count.</summary>
    internal int Components => Color is JpegColor.Gray or JpegColor.WhiteIsZero ? 1 : TiffRedGreenBlue8.Components;

    /// <summary>Gets the default Rec. 601 luma coefficients in thousandths.</summary>
    private static ReadOnlySpan<uint> LumaCoefficients => [RedNumerator, GreenNumerator, BlueNumerator];

    /// <summary>Gets the full-range reference levels used by the JPEG converter.</summary>
    private static ReadOnlySpan<uint> FullRange => [0, byte.MaxValue, NeutralChroma, byte.MaxValue, NeutralChroma, byte.MaxValue];

    /// <summary>Accepts the ordinary grayscale, red-green-blue and luma-chroma layouts in TIFF Technical Note 2.</summary>
    /// <param name="fields">The TIFF directory fields.</param>
    /// <param name="samples">The raster's sample representation.</param>
    /// <param name="coding">The TIFF compression settings.</param>
    /// <returns>The container's interpretation of the JPEG segments.</returns>
    /// <exception cref="NotSupportedException">The page does not use supported eight-bit chunky JPEG samples.</exception>
    internal static TiffJpegLayout Read(TiffPageFields fields, TiffSampleLayout samples, TiffSegmentFormat coding)
    {
        var color = ReadColor((ulong)samples.Photo, (ulong)samples.Samples);
        if (samples.Bits != TiffSampleLayout.ByteBits || samples.Format != TiffSampleLayout.UnsignedInteger
            || samples.Planar || samples.HorizontalPredictor || coding.LeastSignificantBitFirst)
        {
            throw new NotSupportedException("TIFF JPEG requires unsigned, 8-bit, chunky samples without prediction or bit reversal.");
        }

        var sampling = color == JpegColor.LumaChroma ? ReadSubsampling(fields) : new ImageSize(1, 1);
        return new(color, sampling, fields.RawValues(TiffTag.JpegTables, TiffFieldType.Undefined));
    }

    /// <summary>Selects the TIFF photometric interpretation and rejects additional samples.</summary>
    /// <param name="photo">The TIFF photometric tag.</param>
    /// <param name="samples">The declared samples per pixel.</param>
    /// <returns>The JPEG output interpretation.</returns>
    /// <exception cref="NotSupportedException">The declared photometric interpretation or sample count is not supported.</exception>
    internal static JpegColor ReadColor(ulong photo, ulong samples) => photo switch
    {
        (ulong)TiffPhotometric.BlackIsZero when samples == 1 => JpegColor.Gray,
        (ulong)TiffPhotometric.WhiteIsZero when samples == 1 => JpegColor.WhiteIsZero,
        (ulong)TiffPhotometric.RedGreenBlue when samples == TiffRedGreenBlue8.Components => JpegColor.RedGreenBlue,
        (ulong)TiffPhotometric.LumaChroma when samples == TiffRedGreenBlue8.Components => JpegColor.LumaChroma,
        _ => throw new NotSupportedException("Unsupported TIFF JPEG color interpretation or extra samples."),
    };

    /// <summary>Checks the TIFF Technical Note 2 luma grid.</summary>
    /// <param name="horizontal">The horizontal factor.</param>
    /// <param name="vertical">The vertical factor.</param>
    /// <returns>The checked luma sampling factors.</returns>
    /// <exception cref="InvalidDataException">A factor is not supported by TIFF.</exception>
    internal static ImageSize ValidateSampling(ulong horizontal, ulong vertical) => IsFactor(horizontal) && IsFactor(vertical)
        ? new((int)horizontal, (int)vertical)
        : throw new InvalidDataException("Invalid TIFF JPEG chroma subsampling.");

    /// <summary>Requires the color conversion implemented by the shared JPEG pixel decoder.</summary>
    /// <param name="header">TIFF byte order.</param>
    /// <param name="position">The chroma positioning tag.</param>
    /// <param name="coefficients">Optional Rec. 601 coefficients.</param>
    /// <param name="references">Optional full-range reference codes.</param>
    /// <exception cref="NotSupportedException">The declared color conversion is not supported.</exception>
    internal static void CheckLumaChroma(TiffDirectoryHeader header, ulong position, ReadOnlySpan<byte> coefficients, ReadOnlySpan<byte> references)
    {
        const uint CoefficientScale = 1_000;
        if (position != 1 || !MatchesRationals(header, coefficients, LumaCoefficients, CoefficientScale)
            || !MatchesRationals(header, references, FullRange, 1))
        {
            throw new NotSupportedException("TIFF JPEG support uses centered, full-range Rec. 601 YCbCr.");
        }
    }

    /// <summary>Reads the JPEG luma sampling and checks that the default luma-chroma transform applies.</summary>
    /// <param name="fields">The TIFF directory fields.</param>
    /// <returns>The horizontal and vertical luma factors.</returns>
    /// <exception cref="InvalidDataException">The subsampling values do not describe a valid JPEG luma-chroma grid.</exception>
    private static ImageSize ReadSubsampling(TiffPageFields fields)
    {
        const int FactorCount = 2;
        CheckLumaChroma(
            fields.Header,
            fields.Scalar(TiffTag.LumaChromaPositioning, 1),
            fields.RawValues(TiffTag.LumaChromaCoefficients, TiffFieldType.Rational),
            fields.RawValues(TiffTag.ReferenceBlackWhite, TiffFieldType.Rational));
        var subsampling = fields.Integers(TiffTag.LumaChromaSubsampling);
        if (subsampling.Count == 0)
        {
            return new(TiffLumaChromaFormat.DefaultSampling, TiffLumaChromaFormat.DefaultSampling);
        }

        if (subsampling.Count != FactorCount)
        {
            throw new InvalidDataException("Invalid TIFF JPEG chroma subsampling.");
        }

        return ValidateSampling(subsampling.Get(0), subsampling.Get(1));
    }

    /// <summary>Checks a TIFF luma-chroma subsampling factor.</summary>
    /// <param name="value">The stored factor.</param>
    /// <returns>Whether the value is 1, 2, or 4.</returns>
    private static bool IsFactor(ulong value)
    {
        const ulong Half = 2;
        const ulong Quarter = 4;
        return value is 1 or Half or Quarter;
    }

    /// <summary>Matches optional rational fields to the standard JPEG interpretation.</summary>
    /// <param name="header">TIFF byte order.</param>
    /// <param name="values">The encoded rational values, or empty when omitted.</param>
    /// <param name="expected">The default numerators.</param>
    /// <param name="scale">The common default denominator.</param>
    /// <returns>Whether the field is absent or represents the expected values.</returns>
    /// <exception cref="InvalidDataException">The rational field has the wrong length or a zero denominator.</exception>
    private static bool MatchesRationals(TiffDirectoryHeader header, ReadOnlySpan<byte> values, ReadOnlySpan<uint> expected, uint scale)
    {
        const int RationalBytes = sizeof(uint) + sizeof(uint);
        const double CoefficientRoundoff = 0.0000001;
        if (values.IsEmpty)
        {
            return true;
        }

        if (values.Length != expected.Length * RationalBytes)
        {
            throw new InvalidDataException("A TIFF JPEG rational field has the wrong number of values.");
        }

        foreach (var numerator in expected)
        {
            var denominator = header.ReadUInt32(values[sizeof(uint)..]);
            if (denominator == 0)
            {
                throw new InvalidDataException("A TIFF JPEG rational field has a zero denominator.");
            }

            // Writers often serialize the defaults through a single-precision float.
            if (Math.Abs((header.ReadUInt32(values) / (double)denominator) - (numerator / (double)scale)) > CoefficientRoundoff)
            {
                return false;
            }

            values = values[RationalBytes..];
        }

        return true;
    }
}
