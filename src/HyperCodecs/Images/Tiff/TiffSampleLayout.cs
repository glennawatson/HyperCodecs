// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>The sample representation and alpha channel of a TIFF page.</summary>
/// <param name="Bits">The number of bits per sample.</param>
/// <param name="Samples">The number of stored samples per pixel.</param>
/// <param name="ColorSamples">The number of leading color channels.</param>
/// <param name="Photo">The meaning of the color channels.</param>
/// <param name="Format">The numeric representation of each sample.</param>
/// <param name="Alpha">The alpha sample index, or -1 when absent.</param>
/// <param name="Associated">Whether color samples are associated with alpha.</param>
/// <param name="Planar">Whether each component has its own strips or tiles.</param>
/// <param name="LittleEndian">Whether multi-byte samples are little endian.</param>
/// <param name="HorizontalPredictor">Whether to undo horizontal differencing.</param>
internal readonly record struct TiffSampleLayout(
    int Bits,
    int Samples,
    int ColorSamples,
    TiffPhotometric Photo,
    uint Format,
    int Alpha,
    bool Associated,
    bool Planar,
    bool LittleEndian,
    bool HorizontalPredictor)
{
    /// <summary>The bit depth of an octet.</summary>
    internal const int ByteBits = 8;

    /// <summary>The bit depth of a 16-bit sample.</summary>
    internal const int ShortBits = 16;

    /// <summary>The bit depth of a 32-bit sample.</summary>
    internal const int LongBits = 32;

    /// <summary>SampleFormat 1 stores unsigned integers.</summary>
    internal const uint UnsignedInteger = 1;

    /// <summary>SampleFormat 2 stores signed integers.</summary>
    internal const uint SignedInteger = 2;

    /// <summary>SampleFormat 3 stores floating point samples.</summary>
    internal const uint FloatingPoint = 3;

    /// <summary>PlanarConfiguration 2 stores each sample in its own segment grid.</summary>
    internal const uint SeparatePlanes = 2;

    /// <summary>Predictor 2 stores differences between neighboring pixels.</summary>
    private const uint HorizontalDifferencing = 2;

    /// <summary>Gets the number of separate encoded planes.</summary>
    internal int Planes => Planar ? Samples : 1;

    /// <summary>Gets the number of components in an interleaved pixel within one segment.</summary>
    internal int SegmentSamples => Planar ? 1 : Samples;

    /// <summary>Gets whether one unsigned sample stores each black or white pixel.</summary>
    internal bool IsBilevel => this is { Bits: 1, Samples: 1, Format: UnsignedInteger, Photo: TiffPhotometric.WhiteIsZero or TiffPhotometric.BlackIsZero };

    /// <summary>Reads and validates the sample-related fields.</summary>
    /// <param name="fields">The selected directory.</param>
    /// <returns>The decoded sample layout.</returns>
    /// <exception cref="InvalidDataException">The declared number of samples is invalid.</exception>
    internal static TiffSampleLayout Read(TiffPageFields fields)
    {
        var sampleCount = fields.Scalar(TiffTag.SamplesPerPixel, 1);
        if (sampleCount is 0 or > ushort.MaxValue)
        {
            throw new InvalidDataException("Invalid TIFF samples per pixel.");
        }

        var samples = (int)sampleCount;
        var bits = ComponentField(fields.Integers(TiffTag.BitsPerSample), samples, 1);
        var format = ComponentField(fields.Integers(TiffTag.SampleFormat), samples, UnsignedInteger);
        var planar = fields.Scalar(TiffTag.PlanarConfiguration, 1);
        var predictor = fields.Scalar(TiffTag.Predictor, 1);
        var photo = (TiffPhotometric)fields.Scalar(TiffTag.Photometric, uint.MaxValue);
        var extras = fields.Integers(TiffTag.ExtraSamples);
        var color = ColorChannels(photo, samples, extras.Count, fields);
        ValidateColorChannels(photo, samples, extras.Count, color);
        var alpha = ReadAlpha(extras, color, samples, photo);
        ValidatePlanarPredictor(bits, format, planar, predictor);
        ValidateDepth(bits, format);
        ValidateColorDepth(bits, format, photo);
        return new((int)bits, samples, color, photo, format, alpha.Index, alpha.Associated, planar == SeparatePlanes && samples > 1, fields.Header.LittleEndian, predictor == HorizontalDifferencing);
    }

    /// <summary>Computes the packed row stride of one strip or tile.</summary>
    /// <param name="width">The stored strip or tile width.</param>
    /// <returns>The number of bytes per row, including partial byte padding.</returns>
    /// <exception cref="InvalidDataException">The packed row cannot fit in a span.</exception>
    internal int RowBytes(int width)
    {
        var row = (((long)width * Bits * SegmentSamples) + (ByteBits - 1)) / ByteBits;
        return row <= int.MaxValue ? (int)row : throw new InvalidDataException("A TIFF row is too wide.");
    }

    /// <summary>Reads a uniform sample setting; the TIFF stores one value per component.</summary>
    /// <param name="field">The component values.</param>
    /// <param name="samples">The total sample count.</param>
    /// <param name="defaultValue">The value for an absent field.</param>
    /// <returns>The uniform value.</returns>
    /// <exception cref="InvalidDataException">The field count or value range is inconsistent with the page.</exception>
    /// <exception cref="NotSupportedException">Different components have different settings.</exception>
    private static uint ComponentField(TiffIntegerField field, int samples, uint defaultValue)
    {
        if (field.Count == 0)
        {
            return defaultValue;
        }

        var first = field.Get(0);
        if (field.Count != samples || first > uint.MaxValue)
        {
            throw new InvalidDataException("The TIFF component field does not match the sample count.");
        }

        for (var index = 1; index < samples; index++)
        {
            if (field.Get(index) != first)
            {
                throw new NotSupportedException("TIFF components with differing formats or depths are not supported.");
            }
        }

        return (uint)first;
    }

    /// <summary>Determines the number of components belonging to the color model.</summary>
    /// <param name="photo">The photometric interpretation.</param>
    /// <param name="samples">The stored sample count.</param>
    /// <param name="extras">The explicitly marked non-color sample count.</param>
    /// <param name="fields">The selected directory.</param>
    /// <returns>The number of leading color channels.</returns>
    /// <exception cref="NotSupportedException">The photometric interpretation is not supported.</exception>
    private static int ColorChannels(TiffPhotometric photo, int samples, int extras, TiffPageFields fields)
    {
        const int CyanMagentaYellowBlackChannels = 4;
        return photo switch
        {
            TiffPhotometric.WhiteIsZero or TiffPhotometric.BlackIsZero or TiffPhotometric.Palette or TiffPhotometric.Mask => 1,
            TiffPhotometric.RedGreenBlue or TiffPhotometric.LumaChroma => TiffRedGreenBlue8.Components,
            TiffPhotometric.Separated when fields.Scalar(TiffTag.InkSet, 1) == 1 => CyanMagentaYellowBlackChannels,
            TiffPhotometric.CieLab => samples - extras,
            _ => throw new NotSupportedException("This TIFF photometric interpretation is not supported."),
        };
    }

    /// <summary>Checks that the color channels and extra samples divide the stored pixel.</summary>
    /// <param name="photo">The photometric interpretation.</param>
    /// <param name="samples">The number of stored channel values.</param>
    /// <param name="extras">The number of explicitly declared extra samples.</param>
    /// <param name="count">The number of color channels.</param>
    /// <exception cref="InvalidDataException">The color channels and extra samples are inconsistent.</exception>
    private static void ValidateColorChannels(TiffPhotometric photo, int samples, int extras, int count)
    {
        if (count <= 0 || count > samples || (extras != 0 && extras != samples - count))
        {
            throw new InvalidDataException("The TIFF color and extra sample counts do not match.");
        }

        if ((photo == TiffPhotometric.Mask && samples != 1)
            || (photo == TiffPhotometric.CieLab && count is not (1 or TiffLabColor.ColorSamples)))
        {
            throw new InvalidDataException("The TIFF channel count does not match its photometric interpretation.");
        }
    }

    /// <summary>Checks that the sample ordering and predictor can be decoded together.</summary>
    /// <param name="bits">The uniform bit depth.</param>
    /// <param name="format">The numerical sample format.</param>
    /// <param name="planar">The stored planar configuration.</param>
    /// <param name="predictor">The stored predictor identifier.</param>
    /// <exception cref="NotSupportedException">The numerical or prediction format has no decoder.</exception>
    private static void ValidatePlanarPredictor(uint bits, uint format, uint planar, uint predictor)
    {
        if (planar is not (1 or SeparatePlanes) || predictor is not (1 or HorizontalDifferencing))
        {
            throw new NotSupportedException("This TIFF planar configuration or predictor is not supported.");
        }

        if (predictor == HorizontalDifferencing && (bits < ByteBits || format == FloatingPoint))
        {
            throw new NotSupportedException("Horizontal TIFF prediction requires byte-aligned integer samples.");
        }
    }

    /// <summary>Checks that every sample can be loaded in its numerical representation.</summary>
    /// <param name="bits">The uniform bit depth.</param>
    /// <param name="format">The numerical sample format.</param>
    /// <exception cref="NotSupportedException">The decoder cannot load a sample in this representation.</exception>
    private static void ValidateDepth(uint bits, uint format)
    {
        var supported = format switch
        {
            UnsignedInteger or SignedInteger => IsIntegerDepth(bits),
            FloatingPoint => bits == LongBits,
            _ => false,
        };

        if (!supported)
        {
            throw new NotSupportedException("This TIFF sample depth or numerical format is not supported.");
        }
    }

    /// <summary>Checks whether an integral sample fits the packed or byte-aligned reader.</summary>
    /// <param name="bits">The number of bits per sample.</param>
    /// <returns>Whether the integer sample depth is supported.</returns>
    private static bool IsIntegerDepth(uint bits)
    {
        const int TwoBits = 2;
        const int FourBits = 4;
        return bits is 1 or TwoBits or FourBits or ByteBits or ShortBits or LongBits;
    }

    /// <summary>Checks the bit depth of color models that require a specific sample representation.</summary>
    /// <param name="bits">The uniform bit depth.</param>
    /// <param name="format">The numerical sample format.</param>
    /// <param name="photo">The color interpretation.</param>
    /// <exception cref="InvalidDataException">The sample representation conflicts with the color model.</exception>
    private static void ValidateColorDepth(uint bits, uint format, TiffPhotometric photo)
    {
        if ((photo == TiffPhotometric.Palette && (bits > ShortBits || format != UnsignedInteger))
            || (photo == TiffPhotometric.Mask && (bits != 1 || format != UnsignedInteger))
            || (photo == TiffPhotometric.CieLab && (bits != ByteBits || format != UnsignedInteger)))
        {
            throw new InvalidDataException("The TIFF sample depth does not match its photometric interpretation.");
        }
    }

    /// <summary>Finds the first declared alpha sample.</summary>
    /// <param name="extras">The ExtraSamples field.</param>
    /// <param name="colors">The number of leading color samples.</param>
    /// <param name="samples">The number of stored samples.</param>
    /// <param name="photo">The photometric interpretation.</param>
    /// <returns>The alpha index and association flag.</returns>
    private static TiffAlpha ReadAlpha(TiffIntegerField extras, int colors, int samples, TiffPhotometric photo)
    {
        const ulong StraightAlpha = 2;
        for (var index = 0; index < extras.Count; index++)
        {
            var kind = extras.Get(index);
            if (kind is 1 or StraightAlpha)
            {
                return new(colors + index, kind == 1);
            }
        }

        // Some writers omit ExtraSamples when they store red-green-blue-alpha or gray with alpha.
        return new(extras.Count == 0 && colors < samples && photo != TiffPhotometric.Mask ? colors : -1, false);
    }

    /// <summary>The location and association of an optional alpha sample.</summary>
    /// <param name="Index">The sample index, or -1.</param>
    /// <param name="Associated">Whether color needs unassociation.</param>
    private readonly record struct TiffAlpha(int Index, bool Associated);
}
