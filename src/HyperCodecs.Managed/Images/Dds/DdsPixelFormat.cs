// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Dds;

/// <summary>Reads the legacy DDS_PIXELFORMAT masks and validates their placement.</summary>
internal static class DdsPixelFormat
{
    /// <summary>Indicates that the layout includes an alpha channel.</summary>
    internal const uint AlphaPixels = 0x1;

    /// <summary>Indicates that the layout is specified by four-character code.</summary>
    internal const uint FourCharacterCode = 0x4;

    /// <summary>Indicates a mask-based RGB layout.</summary>
    internal const uint RedGreenBlue = 0x40;

    /// <summary>The complete DDS_PIXELFORMAT length.</summary>
    internal const int ByteCount = 32;

    /// <summary>The double word index of the format flags.</summary>
    internal const int FlagsField = 1;

    /// <summary>The double word index of the four-character code value.</summary>
    internal const int FourCharacterCodeField = 2;

    /// <summary>The double word index of the source bit count.</summary>
    internal const int BitsField = 3;

    /// <summary>The double word index of the red or luminance mask.</summary>
    internal const int RedField = 4;

    /// <summary>The double word index of the green mask.</summary>
    internal const int GreenField = 5;

    /// <summary>The double word index of the blue mask.</summary>
    internal const int BlueField = 6;

    /// <summary>The double word index of the alpha mask.</summary>
    internal const int AlphaField = 7;

    /// <summary>Indicates an alpha-only layout.</summary>
    private const uint AlphaOnly = 0x2;

    /// <summary>Indicates a luminance or luminance-alpha layout.</summary>
    private const uint Luminance = 0x20000;

    /// <summary>Reads a legacy RGB, luminance, or alpha-only layout.</summary>
    /// <param name="format">The validated DDS_PIXELFORMAT bytes.</param>
    /// <param name="flags">The pixel-format flags.</param>
    /// <returns>The validated channel positions.</returns>
    /// <exception cref="InvalidDataException">A channel mask is invalid for the bit count.</exception>
    /// <exception cref="NotSupportedException">The pixel layout is unsupported.</exception>
    internal static DdsMasks ReadMasks(ReadOnlySpan<byte> format, uint flags)
    {
        var bits = Get(format, BitsField);
        const int wordBits = sizeof(ushort) * DdsBlockColor.ByteBits;
        const int redGreenBlueBits = DdsMasks.RedGreenBlue24Bytes * DdsBlockColor.ByteBits;
        const int doubleWordBits = sizeof(uint) * DdsBlockColor.ByteBits;
        if (bits is not (DdsBlockColor.ByteBits or wordBits or redGreenBlueBits or doubleWordBits))
        {
            throw new NotSupportedException("The DDS packed pixel size is unsupported.");
        }

        var bytes = (int)(bits / DdsBlockColor.ByteBits);
        var alpha = (flags & (AlphaOnly | AlphaPixels)) != 0 ? ReadMask(format, AlphaField, (int)bits) : 0;
        if ((flags & AlphaOnly) != 0)
        {
            return AlphaMasks(bytes, alpha, bits);
        }

        var red = ReadMask(format, RedField, (int)bits);
        return (flags & Luminance) != 0 ? LuminanceMasks(bytes, red, alpha) : ColorMasks(format, flags, bytes, red, alpha);
    }

    /// <summary>Reads a double word at a checked fixed index in the format header.</summary>
    /// <param name="format">The format header.</param>
    /// <param name="field">The index of the double word.</param>
    /// <returns>The unsigned field value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint Get(ReadOnlySpan<byte> format, int field) => BinaryPrimitives.ReadUInt32LittleEndian(format[(field * sizeof(uint))..]);

    /// <summary>Builds the masks for a legacy alpha-only format.</summary>
    /// <param name="bytes">The width of each pixel, in bytes.</param>
    /// <param name="alpha">The declared opacity mask, if supplied.</param>
    /// <param name="bits">The width of each pixel, in bits.</param>
    /// <returns>An alpha-only pixel layout.</returns>
    private static DdsMasks AlphaMasks(int bytes, uint alpha, uint bits) =>
        new(bytes, 0, 0, 0, alpha != 0 ? alpha : (1UL << (int)bits) - 1);

    /// <summary>Repeats the luminance channel across all three output colours.</summary>
    /// <param name="bytes">The width of each pixel, in bytes.</param>
    /// <param name="luminance">The luminance mask.</param>
    /// <param name="alpha">The optional opacity mask.</param>
    /// <returns>The luminance layout.</returns>
    /// <exception cref="InvalidDataException">The luminance mask is absent or overlaps opacity.</exception>
    private static DdsMasks LuminanceMasks(int bytes, uint luminance, uint alpha)
    {
        if (luminance == 0 || (luminance & alpha) != 0)
        {
            throw new InvalidDataException("The DDS luminance mask is missing or overlaps alpha.");
        }

        return new(bytes, luminance, luminance, luminance, alpha);
    }

    /// <summary>Reads three non-overlapping RGB masks and optional opacity.</summary>
    /// <param name="format">The DDS_PIXELFORMAT bytes.</param>
    /// <param name="flags">The format flags.</param>
    /// <param name="bytes">The width of each pixel, in bytes.</param>
    /// <param name="red">The red mask.</param>
    /// <param name="alpha">The optional opacity mask.</param>
    /// <returns>The complete packed colour layout.</returns>
    /// <exception cref="NotSupportedException">The layout is not RGB.</exception>
    /// <exception cref="InvalidDataException">A colour mask is absent or overlaps another channel.</exception>
    private static DdsMasks ColorMasks(ReadOnlySpan<byte> format, uint flags, int bytes, uint red, uint alpha)
    {
        if ((flags & RedGreenBlue) == 0)
        {
            throw new NotSupportedException("The legacy DDS pixel format is unsupported.");
        }

        var green = ReadMask(format, GreenField, bytes * DdsBlockColor.ByteBits);
        var blue = ReadMask(format, BlueField, bytes * DdsBlockColor.ByteBits);
        if (red == 0 || green == 0 || blue == 0 || (red & green) != 0 || ((red | green) & blue) != 0 || ((red | green | blue) & alpha) != 0)
        {
            throw new InvalidDataException("The DDS colour masks are missing or overlap.");
        }

        return new(bytes, red, green, blue, alpha);
    }

    /// <summary>Checks a mask for contiguous bits within the packed pixel.</summary>
    /// <param name="format">The DDS_PIXELFORMAT bytes.</param>
    /// <param name="field">The double word containing the mask.</param>
    /// <param name="bits">The packed pixel bit count.</param>
    /// <returns>The channel mask, which may be absent.</returns>
    /// <exception cref="InvalidDataException">The mask extends past the pixel or includes gaps.</exception>
    private static uint ReadMask(ReadOnlySpan<byte> format, int field, int bits)
    {
        var mask = Get(format, field);
        var shifted = mask >> BitOperations.TrailingZeroCount(mask);
        if (((ulong)mask >> bits) != 0 || (shifted & (shifted + 1)) != 0)
        {
            throw new InvalidDataException("A DDS channel mask is not contiguous or does not fit its pixel.");
        }

        return mask;
    }
}
