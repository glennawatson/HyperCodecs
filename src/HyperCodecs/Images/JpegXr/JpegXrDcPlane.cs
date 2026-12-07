// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Images.JpegXr;

/// <summary>The coding and quantization parameters of an opaque DC image plane.</summary>
/// <param name="Color">Whether the plane carries chroma components in addition to luma.</param>
/// <param name="Scaled">Whether the plane uses scaled transforms and quantizers.</param>
/// <param name="Uniform">Whether the quantizers are provided at image-plane level.</param>
/// <param name="Quantizers">The image-plane quantizers, when present.</param>
internal readonly record struct JpegXrDcPlane(bool Color, bool Scaled, bool Uniform, JpegXrCoefficients Quantizers)
{
    /// <summary>The size of one quantizer and of the reserved 4:4:4 fields.</summary>
    private const int ByteBits = 8;

    /// <summary>The width of the internal color format field.</summary>
    private const int ColourBits = 3;

    /// <summary>The width of the frequency-band presence field.</summary>
    private const int BandBits = 4;

    /// <summary>The width of the quantizer component-sharing field.</summary>
    private const int QuantizationModeBits = 2;

    /// <summary>The internal format code for one luma channel.</summary>
    private const uint YOnly = 0;

    /// <summary>The internal format code for full-resolution chroma.</summary>
    private const uint Yuv444 = 3;

    /// <summary>The output color format code accepted for a three-component plane.</summary>
    private const uint Rgb = 7;

    /// <summary>The band code for a plane with only DC coefficients.</summary>
    private const uint ConstantCoefficientsOnly = 3;

    /// <summary>Reads the plane header and its quantizers when they are uniform across the image.</summary>
    /// <param name="reader">The bits after the image header.</param>
    /// <param name="outputColor">The output color format from the image header.</param>
    /// <returns>The DC plane and any image-level quantizers.</returns>
    internal static JpegXrDcPlane Read(ref MsbBitReader reader, uint outputColor)
    {
        var color = reader.Read(ColourBits);
        var scaled = reader.ReadBit();
        var bands = reader.Read(BandBits);
        CheckFeatures(ref reader, outputColor, color, bands);
        var hasChroma = color == Yuv444;
        if (hasChroma)
        {
            reader.Skip(ByteBits);
        }

        var uniform = reader.ReadBit();
        var quantizers = uniform ? ReadQuantizers(ref reader, hasChroma, scaled) : default;
        reader.Align();
        return new(hasChroma, scaled, uniform, quantizers);
    }

    /// <summary>Reads tile-local quantizers when they are not set by the image plane.</summary>
    /// <param name="reader">The bits at the start of the tile header.</param>
    /// <returns>The quantizers for the tile.</returns>
    internal JpegXrCoefficients GetQuantizers(ref MsbBitReader reader) =>
        Uniform ? Quantizers : ReadQuantizers(ref reader, Color, Scaled);

    /// <summary>Validates the plane features before parsing component-dependent fields.</summary>
    /// <param name="reader">The reader positioned after the band field.</param>
    /// <param name="outputColor">The requested reconstructed format.</param>
    /// <param name="color">The internal color representation of the plane.</param>
    /// <param name="bands">The coding mode for frequency-band presence.</param>
    /// <exception cref="InvalidDataException">The band field is incomplete or reserved.</exception>
    /// <exception cref="NotSupportedException">The plane requires unsupported frequency or color reconstruction.</exception>
    private static void CheckFeatures(ref MsbBitReader reader, uint outputColor, uint color, uint bands)
    {
        if (reader.IsOverrun || bands > ConstantCoefficientsOnly)
        {
            throw new InvalidDataException("The JPEG XR image plane header is truncated or invalid.");
        }

        if (bands != ConstantCoefficientsOnly || (color != YOnly && (color != Yuv444 || outputColor != Rgb)))
        {
            throw new NotSupportedException("JPEG XR decoding supports only DC-band grayscale and full-resolution color (4:4:4).");
        }
    }

    /// <summary>Decodes the component-sharing mode and maps each stored quantizer.</summary>
    /// <param name="reader">The bits at the quantizer fields.</param>
    /// <param name="color">Whether chroma quantizers can be specified.</param>
    /// <param name="scaled">Whether the plane uses the scaled transform.</param>
    /// <returns>The dequantization factors of all components.</returns>
    /// <exception cref="InvalidDataException">The component-sharing mode is reserved.</exception>
    private static JpegXrCoefficients ReadQuantizers(ref MsbBitReader reader, bool color, bool scaled)
    {
        var mode = color ? reader.Read(QuantizationModeBits) : 0;
        var y = (int)reader.Read(ByteBits);
        const uint separate = 1;
        const uint independent = 2;
        if (mode > independent)
        {
            throw new InvalidDataException("A JPEG XR quantizer uses the reserved component mode.");
        }

        var u = mode >= separate ? (int)reader.Read(ByteBits) : y;
        var v = mode == independent ? (int)reader.Read(ByteBits) : u;
        return new(Quantize(y, scaled, 1), Quantize(u, scaled, 0), Quantize(v, scaled, 0));
    }

    /// <summary>Maps a stored quantizer index to the DC dequantization factor in T.832 section 9.8.4.</summary>
    /// <param name="value">The stored quantizer index.</param>
    /// <param name="scaled">Whether to use the scaled mapping.</param>
    /// <param name="scaleShift">The extra luma shift used in the scaled mapping.</param>
    /// <returns>The multiplier applied to a quantized coefficient.</returns>
    private static int Quantize(int value, bool scaled, int scaleShift)
    {
        const int mantissaBase = 16;
        const int mantissaMask = mantissaBase - 1;
        const int mantissaBits = 4;
        const int linearLimit = 32;
        const int middleLimit = 48;
        const int linearRounding = 3;
        const int unscaledShift = 2;
        if (value == 0)
        {
            return 1;
        }

        var mantissa = mantissaBase + (value & mantissaMask);
        var exponent = value >> mantissaBits;
        if (scaled)
        {
            return value < mantissaBase ? value << scaleShift : mantissa << (exponent - 1 + scaleShift);
        }

        return value switch
        {
            < linearLimit => (value + linearRounding) >> unscaledShift,
            < middleLimit => ((mantissa + 1) >> 1) << (exponent - unscaledShift),
            _ => mantissa << (exponent - 1 - unscaledShift),
        };
    }
}
