// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Globalization;
using System.Text;

namespace HyperCodecs.Images.Svg;

/// <summary>A straight-alpha RGBA paint sample.</summary>
/// <param name="Red">The red channel.</param>
/// <param name="Green">The green channel.</param>
/// <param name="Blue">The blue channel.</param>
/// <param name="Alpha">The opacity channel.</param>
internal readonly record struct SvgColor(byte Red, byte Green, byte Blue, byte Alpha)
{
    /// <summary>The width of a short RGB hexadecimal value.</summary>
    private const int ShortRedGreenBlue = 3;

    /// <summary>The width of a short RGBA hexadecimal value.</summary>
    private const int ShortRedGreenBlueAlpha = 4;

    /// <summary>The width of a long RGB hexadecimal value.</summary>
    private const int LongRedGreenBlue = 6;

    /// <summary>The width of a long RGBA hexadecimal value.</summary>
    private const int LongRedGreenBlueAlpha = 8;

    /// <summary>The bit count in a nibble.</summary>
    private const int NibbleBits = 4;

    /// <summary>The bit count in a colour byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The multiplier that expands a hexadecimal nibble to a byte.</summary>
    private const int RepeatNibble = 0x11;

    /// <summary>Reads a CSS hexadecimal, named or functional colour.</summary>
    /// <param name="value">The colour in CSS syntax.</param>
    /// <param name="color">The parsed straight-alpha colour.</param>
    /// <returns>True if the complete value is recognized.</returns>
    internal static bool TryRead(ReadOnlySpan<char> value, out SvgColor color)
    {
        color = default;
        if (value.IsEmpty)
        {
            return false;
        }

        if (value[0] == '#')
        {
            return TryReadHex(value[1..], out color);
        }

        if (value[^1] == ')')
        {
            return TryReadRedGreenBlue(value, out color);
        }

        if (!SvgNamedColors.TryRead(value, out var redGreenBlueAlpha))
        {
            return false;
        }

        color = DecodeLong(redGreenBlueAlpha);
        return true;
    }

    /// <summary>Rounds and clamps a colour channel to the output byte range.</summary>
    /// <param name="value">The channel in byte units before clamping.</param>
    /// <returns>The nearest representable output byte.</returns>
    internal static byte ToByte(float value) => (byte)MathF.Round(Math.Clamp(value, 0, byte.MaxValue));

    /// <summary>Expands short or long CSS RGB and RGBA colours.</summary>
    /// <param name="value">The hexadecimal digits without the prefix.</param>
    /// <param name="color">The expanded channels.</param>
    /// <returns>True for a valid RGB or RGBA sequence.</returns>
    private static bool TryReadHex(ReadOnlySpan<char> value, out SvgColor color)
    {
        color = default;
        if (!uint.TryParse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var packed))
        {
            return false;
        }

        color = value.Length switch
        {
            ShortRedGreenBlue => DecodeShort((packed << NibbleBits) | 0xF),
            ShortRedGreenBlueAlpha => DecodeShort(packed),
            LongRedGreenBlue => DecodeLong((packed << ByteBits) | byte.MaxValue),
            LongRedGreenBlueAlpha => DecodeLong(packed),
            _ => default,
        };
        return value.Length is ShortRedGreenBlue or ShortRedGreenBlueAlpha or LongRedGreenBlue or LongRedGreenBlueAlpha;
    }

    /// <summary>Decodes four repeated hexadecimal nibbles.</summary>
    /// <param name="packed">A packed four-nibble colour.</param>
    /// <returns>The expanded RGBA channels.</returns>
    private static SvgColor DecodeShort(uint packed) =>
        new(Nibble(packed >> (NibbleBits * ShortRedGreenBlue)), Nibble(packed >> ByteBits), Nibble(packed >> NibbleBits), Nibble(packed));

    /// <summary>Expands the low nibble across a full colour byte.</summary>
    /// <param name="value">The value containing the nibble.</param>
    /// <returns>The low nibble repeated across eight bits.</returns>
    private static byte Nibble(uint value) => (byte)((value & 0xF) * RepeatNibble);

    /// <summary>Decodes four packed hexadecimal bytes.</summary>
    /// <param name="packed">The colour with red in the high byte and alpha in the low byte.</param>
    /// <returns>The separate RGBA channels.</returns>
    private static SvgColor DecodeLong(uint packed) =>
        new((byte)(packed >> (ByteBits * ShortRedGreenBlue)), (byte)(packed >> (ByteBits + ByteBits)), (byte)(packed >> ByteBits), (byte)packed);

    /// <summary>Reads comma- or space-separated rgb and rgba channels.</summary>
    /// <param name="value">The CSS colour function.</param>
    /// <param name="color">The clamped RGBA channels.</param>
    /// <returns>True when the function and its channel list are valid.</returns>
    private static bool TryReadRedGreenBlue(ReadOnlySpan<char> value, out SvgColor color)
    {
        color = default;
        var open = value.IndexOf('(');
        if (open < 0 || !IsRedGreenBlueFunction(value[..open]))
        {
            return false;
        }

        var channels = value[(open + 1)..^1];
        var red = ReadChannel(ref channels, byte.MaxValue);
        var green = ReadChannel(ref channels, byte.MaxValue);
        var blue = ReadChannel(ref channels, byte.MaxValue);
        var alpha = channels.IsEmpty ? 1 : ReadChannel(ref channels, 1);
        if (!channels.IsEmpty || !float.IsFinite(red + green + blue + alpha))
        {
            return false;
        }

        color = new(ToByte(red), ToByte(green), ToByte(blue), ToByte(alpha * byte.MaxValue));
        return true;
    }

    /// <summary>Matches CSS RGB function names without converting the attribute to another string.</summary>
    /// <param name="name">The function name before the opening parenthesis.</param>
    /// <returns>True for rgb or rgba with any ASCII casing.</returns>
    private static bool IsRedGreenBlueFunction(ReadOnlySpan<char> name) =>
        Ascii.EqualsIgnoreCase(name, "rgb"u8) || Ascii.EqualsIgnoreCase(name, "rgba"u8);

    /// <summary>Reads one RGB or alpha channel, including CSS percentages.</summary>
    /// <param name="channels">The unread portion of the channel list.</param>
    /// <param name="relative">The result for a channel percentage of 100.</param>
    /// <returns>The channel value, or NaN for invalid syntax.</returns>
    private static float ReadChannel(scoped ref ReadOnlySpan<char> channels, float relative)
    {
        channels = channels.TrimStart(" ,/\r\n\t");
        var end = channels.IndexOfAny(" ,/\r\n\t");
        if (end < 0)
        {
            end = channels.Length;
        }

        var result = SvgLengths.Read(channels[..end], relative, float.NaN);
        channels = channels[end..].Trim();
        return result;
    }
}
