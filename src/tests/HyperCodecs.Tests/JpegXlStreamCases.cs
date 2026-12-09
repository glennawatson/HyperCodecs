// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Supplies the cases and bit writers shared by the JPEG XL Modular stream tests.</summary>
public static class JpegXlStreamCases
{
    /// <summary>The token of a threshold of minus one.</summary>
    internal const uint MinusOne = 1;

    /// <summary>The property number of the coded channel.</summary>
    internal const uint ChannelProperty = 0;

    /// <summary>The property number of the weighted predictor error.</summary>
    internal const uint WeightedErrorProperty = 0x0F;

    /// <summary>The property number of the first previous-channel property.</summary>
    private const uint PreviousChannelProperty = 0x10;

    /// <summary>The first variant that needs the long selector.</summary>
    private const int LongBase = 0x0A;

    /// <summary>The first variant after the short selector.</summary>
    private const int ShortBase = 0x02;

    /// <summary>The last variant the medium selector describes.</summary>
    private const int LastMedium = 0x11;

    /// <summary>The variant that is the lifting transform.</summary>
    private const int Lifting = 0x06;

    /// <summary>The width of a four-way selector.</summary>
    private const int Selector = 0x02;

    /// <summary>The number of bits of the extra channel count of the longest palette selector.</summary>
    private const int ExtendedChannelBits = 0x0D;

    /// <summary>Supplies predictors with the plane that unit residuals produce in a three by two image.</summary>
    /// <returns>The cases.</returns>
    public static IEnumerable<Func<JpegXlPlaneCase>> Predictors()
    {
        yield return static () => new("zero", 0, [1, 1, 1, 1, 1, 1]);
        yield return static () => new("left", 1, [1, 0x02, 0x03, 0x02, 0x03, 0x04]);
        yield return static () => new("top right", 0x07, [1, 0x02, 0x03, 0x03, 0x04, 0x04]);
        yield return static () => new("top left", 0x08, [1, 0x02, 0x03, 0x02, 0x02, 0x03]);
        yield return static () => new("left left", 0x09, [1, 0x02, 0x02, 0x02, 0x03, 0x03]);
        yield return static () => new("average of top and top right", 0x0C, [1, 0x02, 0x03, 0x02, 0x03, 0x04]);
    }

    /// <summary>Supplies properties with the plane two leaves produce in a two by two image.</summary>
    /// <returns>The cases.</returns>
    public static IEnumerable<Func<JpegXlPropertyCase>> Properties()
    {
        yield return static () => new("channel", ChannelProperty, 0, [0x0A, 0x0A, 0x0A, 0x0A]);
        yield return static () => new("stream", 1, MinusOne, [0x05, 0x05, 0x05, 0x05]);
        yield return static () => new("row", 0x02, 0, [0x0A, 0x0A, 0x05, 0x05]);
        yield return static () => new("column", 0x03, 0, [0x0A, 0x05, 0x0A, 0x05]);
        yield return static () => new("top magnitude", 0x04, 0, [0x0A, 0x05, 0x05, 0x05]);
        yield return static () => new("left magnitude", 0x05, 0, [0x0A, 0x05, 0x05, 0x05]);
        yield return static () => new("top", 0x06, 0, [0x0A, 0x05, 0x05, 0x05]);
        yield return static () => new("left", 0x07, 0, [0x0A, 0x05, 0x05, 0x05]);
        yield return static () => new("previous gradient error", 0x08, 0, [0x0A, 0x05, 0x05, 0x0A]);
        yield return static () => new("gradient", 0x09, 0, [0x0A, 0x05, 0x05, 0x0A]);
        yield return static () => new("left to diagonal", 0x0A, MinusOne, [0x05, 0x05, 0x05, 0x05]);
        yield return static () => new("diagonal to top", 0x0B, MinusOne, [0x05, 0x05, 0x05, 0x05]);
        yield return static () => new("top to right", 0x0C, MinusOne, [0x05, 0x05, 0x05, 0x05]);
        yield return static () => new("top difference", 0x0D, MinusOne, [0x05, 0x05, 0x05, 0x05]);
        yield return static () => new("left difference", 0x0E, MinusOne, [0x05, 0x05, 0x05, 0x05]);
    }

    /// <summary>Supplies properties of the previous channel with the green plane they produce.</summary>
    /// <returns>The cases.</returns>
    public static IEnumerable<Func<JpegXlPropertyCase>> PreviousChannelProperties()
    {
        yield return static () => new("magnitude", PreviousChannelProperty, 0x08, [0x0A, 0x05, 0x05, 0x0A]);
        yield return static () => new("value", PreviousChannelProperty + 1, 0x04, [0x05, 0x05, 0x05, 0x0A]);
        yield return static () => new("error magnitude", PreviousChannelProperty + 0x02, 0x0A, [0x0A, 0x05, 0x0A, 0x05]);
        yield return static () => new("error", PreviousChannelProperty + 0x03, 0x08, [0x0A, 0x05, 0x0A, 0x0A]);
        yield return static () => new("channel that does not exist", PreviousChannelProperty + 0x04, MinusOne, [0x05, 0x05, 0x05, 0x05]);
    }

    /// <summary>Supplies colour transform variants with the pixel one sample of coded values produces.</summary>
    /// <returns>The cases.</returns>
    public static IEnumerable<Func<JpegXlTransformCase>> ColourTransforms()
    {
        yield return static () => new("no prediction", 0, [0x0A, 0x14, 0x1E], [0x0A, 0x14, 0x1E]);
        yield return static () => new("third from first", 1, [0x0A, 0x14, 0x1E], [0x0A, 0x14, 0x28]);
        yield return static () => new("second from first", 0x02, [0x0A, 0x14, 0x1E], [0x0A, 0x1E, 0x1E]);
        yield return static () => new("second and third from first", 0x03, [0x0A, 0x14, 0x1E], [0x0A, 0x1E, 0x28]);
        yield return static () => new("second from the average", 0x04, [0x0A, 0x14, 0x1E], [0x0A, 0x28, 0x1E]);
        yield return static () => new("second from the average of the new third", 0x05, [0x0A, 0x14, 0x1E], [0x0A, 0x2D, 0x28]);
        yield return static () => new("lifting", Lifting, [0x3C, 0x14, 0x0A], [0x41, 0x41, 0x2D]);
        yield return static () => new("rotated", 0x07, [0x0A, 0x14, 0x1E], [0x1E, 0x0A, 0x14]);
        yield return static () => new("flipped", 0x15, [0x0A, 0x14, 0x1E], [0x0A, 0x1E, 0x14]);
    }

    /// <summary>Supplies transform lists that the decoder does not support.</summary>
    /// <returns>The cases.</returns>
    public static IEnumerable<Func<JpegXlStreamCase>> UnsupportedTransforms()
    {
        yield return static () => new("nine transforms", static bits => WriteFields(bits, 0x02, Selector, 0x07, 0x04));
        yield return static () => new("many transforms", static bits => WriteFields(bits, 0x03, Selector, 0, 0x08));
        yield return static () => new("squeeze", static bits => WriteFields(bits, 1, Selector, 0x02, Selector));
        yield return static () => new("transform of a meta channel", WriteMetaChannelTransforms);
    }

    /// <summary>Supplies transform lists that the stream cannot describe.</summary>
    /// <returns>The cases.</returns>
    public static IEnumerable<Func<JpegXlStreamCase>> InvalidTransforms()
    {
        yield return static () => new("colour transform past the last channel", static bits => WriteColourTransform(bits, 0x02, 0));
        yield return static () => new("colour transform variant out of range", static bits => WriteFields(bits, 1, Selector, 0, Selector, 0, Selector, 0, 0x03, 0x03, Selector, 0x20, 0x06));
    }

    /// <summary>Writes pairs of a value and its bit width.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="fields">The values and widths, alternating.</param>
    internal static void WriteFields(JpegXlTestBits bits, params uint[] fields)
    {
        for (var index = 0; index < fields.Length; index += Selector)
        {
            bits.Write(fields[index], (int)fields[index + 1]);
        }
    }

    /// <summary>Writes a one-transform list holding a colour transform of three channels.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="start">The first channel.</param>
    /// <param name="variant">The variant, from zero to forty-one.</param>
    internal static void WriteColourTransform(JpegXlTestBits bits, uint start, int variant)
    {
        WriteFields(bits, 1, Selector, 0, Selector, 0, Selector, start, 0x03);
        WriteVariant(bits, variant);
    }

    /// <summary>Writes a one-transform list holding a palette of the first channels.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="channelSelector">The selector of the number of channels the palette replaces.</param>
    /// <param name="colours">The number of explicit colours.</param>
    internal static void WritePalette(JpegXlTestBits bits, uint channelSelector, uint colours)
    {
        WriteFields(bits, 1, Selector);
        WritePaletteBody(bits, channelSelector, colours);
    }

    /// <summary>Writes the transform list of a palette followed by a colour transform of its own meta channel.</summary>
    /// <param name="bits">The writer.</param>
    private static void WriteMetaChannelTransforms(JpegXlTestBits bits)
    {
        WriteFields(bits, 0x02, Selector, 0, 0x04);
        WritePaletteBody(bits, 1, 1);
        WriteFields(bits, 0, Selector, 0, Selector, 0, 0x03);
        WriteVariant(bits, 0);
    }

    /// <summary>Writes the fields of a palette that follow the transform count.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="channelSelector">The selector of the number of channels the palette replaces.</param>
    /// <param name="colours">The number of explicit colours.</param>
    private static void WritePaletteBody(JpegXlTestBits bits, uint channelSelector, uint colours)
    {
        const uint ExtendedSelector = 0x03;
        const uint ExtendedExtra = 0x02;
        WriteFields(bits, 1, Selector, 0, Selector, 0, 0x03, channelSelector, Selector);
        if (channelSelector == ExtendedSelector)
        {
            bits.Write(ExtendedExtra + 1, ExtendedChannelBits);
        }

        WriteFields(bits, 0, Selector, colours, 0x08, 0, Selector, 0, 0x04);
    }

    /// <summary>Writes the colour transform variant.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="variant">The variant, from zero to forty-one.</param>
    private static void WriteVariant(JpegXlTestBits bits, int variant)
    {
        if (variant == Lifting)
        {
            WriteFields(bits, 0, Selector);
        }
        else if (variant < ShortBase)
        {
            WriteFields(bits, 1, Selector, (uint)variant, Selector);
        }
        else if (variant <= LastMedium)
        {
            WriteFields(bits, Selector, Selector, (uint)(variant - ShortBase), 0x04);
        }
        else
        {
            WriteFields(bits, 0x03, Selector, (uint)(variant - LongBase), 0x06);
        }
    }
}
