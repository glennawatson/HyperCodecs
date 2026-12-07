// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXl;

/// <summary>Reads JPEG XL dimensions and image metadata from ISO/IEC 18181-1 Annex D.</summary>
internal static class JpegXlHeader
{
    /// <summary>The longest possible signature and size header in bytes.</summary>
    internal const int SizePrefixLength = 11;

    /// <summary>The reserved signature word at the start of a codestream.</summary>
    private const uint Signature = 0x0AFF;

    /// <summary>Gets the fixed aspect ratios indexed by the size header.</summary>
    private static ReadOnlySpan<byte> AspectRatios => [0x00, 0x00, 0x01, 0x01, 0x0C, 0x0A, 0x04, 0x03, 0x03, 0x02, 0x10, 0x09, 0x05, 0x04, 0x02, 0x01];

    /// <summary>Gets the bit widths of explicitly encoded full-size dimensions.</summary>
    private static ReadOnlySpan<byte> DimensionWidths => [0x09, 0x0D, 0x12, 0x1E];

    /// <summary>Reads stored dimensions from ISO/IEC 18181-1:2024 clause D.2.</summary>
    /// <param name="bits">The reader positioned at the codestream signature.</param>
    /// <returns>The stored dimensions.</returns>
    /// <exception cref="InvalidDataException">The signature or dimensions are invalid.</exception>
    internal static ImageSize ReadSize(ref JpegXlBits bits)
    {
        const int SignatureBits = 16;
        const int AspectBits = 3;
        if (bits.Read(SignatureBits) != Signature)
        {
            throw new InvalidDataException("Invalid JPEG XL codestream signature.");
        }

        var small = bits.Flag();
        var height = ReadDimension(ref bits, small);
        var ratio = (int)bits.Read(AspectBits) * sizeof(ushort);
        var width = ratio == 0 ? ReadDimension(ref bits, small) : (long)height * AspectRatios[ratio] / AspectRatios[ratio + 1];
        if (width is 0 or > int.MaxValue)
        {
            throw new InvalidDataException("Invalid JPEG XL image width.");
        }

        return new((int)width, height);
    }

    /// <summary>Reads supported metadata fields under ISO/IEC 18181-1:2024 clause D.3.</summary>
    /// <param name="bits">The codestream reader.</param>
    /// <returns>The stored geometry and channel layout.</returns>
    internal static JpegXlMetadata Read(ref JpegXlBits bits)
    {
        var size = ReadSize(ref bits);
        RequireSupported(!bits.Flag() && !bits.Flag(), "default XYB or extended image metadata");
        RequireSupported(!bits.Flag() && bits.Read(JpegXlBits.Selector) == 0, "non-8-bit samples");
        _ = bits.Flag();
        var extra = bits.Read(JpegXlBits.Selector);
        RequireSupported(extra <= 1 && (extra == 0 || bits.Flag()), "non-default extra channels");
        RequireSupported(!bits.Flag(), "XYB colour");
        var gray = ReadColour(ref bits);
        RequireSupported(bits.Read(JpegXlBits.Selector) == 0 && bits.Flag(), "image extensions or custom transform data");
        bits.Align();
        return new(size, gray, extra != 0);
    }

    /// <summary>Rejects a coding tool outside the supported JPEG XL subset.</summary>
    /// <param name="supported">Whether the supported condition holds.</param>
    /// <param name="feature">The JPEG XL coding tool that requires support.</param>
    /// <exception cref="NotSupportedException">The coding tool is not implemented.</exception>
    internal static void RequireSupported(bool supported, string feature)
    {
        if (!supported)
        {
            throw new NotSupportedException($"JPEG XL {feature} is not supported.");
        }
    }

    /// <summary>Reads either a small or an explicitly sized dimension.</summary>
    /// <param name="bits">The codestream reader.</param>
    /// <param name="small">Whether the dimension is stored as multiples of eight.</param>
    /// <returns>The dimension in pixels.</returns>
    private static int ReadDimension(ref JpegXlBits bits, bool small)
    {
        const int SmallWidth = 5;
        const int SmallUnit = 8;
        return small
            ? ((int)bits.Read(SmallWidth) + 1) * SmallUnit
            : (int)bits.Read(DimensionWidths[(int)bits.Read(JpegXlBits.Selector)]) + 1;
    }

    /// <summary>Reads the compact sRGB or standard gray colour encoding.</summary>
    /// <param name="bits">The codestream reader.</param>
    /// <returns>Whether the image uses a single colour component.</returns>
    private static bool ReadColour(ref JpegXlBits bits)
    {
        const int ExtendedEnum = 2;
        const int EnumWidth = 4;
        const int SrgbTransfer = 11;
        if (bits.Flag())
        {
            return false;
        }

        RequireSupported(!bits.Flag(), "embedded ICC colour");
        RequireSupported(bits.Read(JpegXlBits.Selector) == 1, "non-default RGB colour encoding");
        RequireSupported(bits.Read(JpegXlBits.Selector) == 1, "custom grayscale white points");
        RequireSupported(
            !bits.Flag() && bits.Read(JpegXlBits.Selector) == ExtendedEnum && bits.Read(EnumWidth) == SrgbTransfer,
            "non-sRGB grayscale transfer");
        _ = bits.Read(JpegXlBits.Selector);
        return true;
    }
}
