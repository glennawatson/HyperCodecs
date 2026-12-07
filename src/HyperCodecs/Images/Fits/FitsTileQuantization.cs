// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Fits;

/// <summary>The image-level parameters of the stored 32-bit integer grids.</summary>
/// <param name="Mode">The applicable method, or unspecified or lossless for unquantized tiles.</param>
/// <param name="Seed">The image's dithering seed, or zero if none is supplied.</param>
/// <param name="Blank">The value reserved for undefined pixels when the row has no ZBLANK column.</param>
/// <param name="CompatibilityExtension">Whether the extension uses CFITSIO's compressed-image default name.</param>
internal readonly record struct FitsTileQuantization(FitsQuantizationMode Mode, int Seed, int? Blank, bool CompatibilityExtension)
{
    /// <summary>Gets whether the primary column contains quantized integers.</summary>
    internal bool Enabled => Mode is FitsQuantizationMode.NoDither or FitsQuantizationMode.Subtractive or FitsQuantizationMode.PreserveZero;

    /// <summary>Gets whether the restoration uses a dithering sequence.</summary>
    internal bool Dithered => Mode is FitsQuantizationMode.Subtractive or FitsQuantizationMode.PreserveZero;

    /// <summary>Reads the quantization method declared by ZQUANTIZ.</summary>
    /// <param name="value">The quoted keyword value.</param>
    /// <returns>The declared method.</returns>
    internal static FitsQuantizationMode Parse(ReadOnlySpan<byte> value) => value switch
    {
        _ when value.SequenceEqual("NONE"u8) => FitsQuantizationMode.Lossless,
        _ when value.SequenceEqual("NO_DITHER"u8) => FitsQuantizationMode.NoDither,
        _ when value.SequenceEqual("SUBTRACTIVE_DITHER_1"u8) => FitsQuantizationMode.Subtractive,
        _ when value.SequenceEqual("SUBTRACTIVE_DITHER_2"u8) => FitsQuantizationMode.PreserveZero,
        _ => FitsQuantizationMode.Unknown,
    };

    /// <summary>Checks the consistency of the scalar columns and resolves the default algorithm.</summary>
    /// <param name="columns">The column declarations in the binary table.</param>
    /// <param name="type">The uncompressed image's BITPIX.</param>
    /// <returns>The resolved parameters.</returns>
    /// <exception cref="InvalidDataException">The scalar columns or dithering seed are missing or inconsistent.</exception>
    internal FitsTileQuantization Resolve(in FitsTileColumns columns, FitsSampleType type)
    {
        if (columns.Scale.Width == 0 && columns.Zero.Width == 0 && !Enabled)
        {
            return this;
        }

        if (Dithered && Seed == 0)
        {
            throw new InvalidDataException("A FITS dithered tile table has no valid ZDITHER0 seed.");
        }

        ValidateColumns(columns, type, Mode);
        return Mode == FitsQuantizationMode.Unspecified ? this with { Mode = FitsQuantizationMode.NoDither } : this;
    }

    /// <summary>Requires both grid coordinates for a quantized floating-point sample type.</summary>
    /// <param name="columns">The available table columns.</param>
    /// <param name="type">The logical sample type.</param>
    /// <param name="mode">The declared method.</param>
    /// <exception cref="InvalidDataException">Required scalar columns or the sample type are invalid.</exception>
    private static void ValidateColumns(in FitsTileColumns columns, FitsSampleType type, FitsQuantizationMode mode)
    {
        if (columns.Scale.Width == 0 || columns.Zero.Width == 0 || mode == FitsQuantizationMode.Lossless || type is not (FitsSampleType.Single or FitsSampleType.Double))
        {
            throw new InvalidDataException("Invalid FITS quantized tile columns.");
        }
    }
}
