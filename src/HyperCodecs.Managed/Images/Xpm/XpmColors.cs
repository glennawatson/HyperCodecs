// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Text;
using System.Text;

namespace HyperCodecs.Images.Xpm;

/// <summary>Converts XPM visual color fields to packed RGBA8.</summary>
internal static class XpmColors
{
    /// <summary>The first field index that can provide a drawable color.</summary>
    private const int MonochromeVisual = 1;

    /// <summary>The field index for a four-level grey visual.</summary>
    private const int FourLevelVisual = 2;

    /// <summary>The field index for other greyscale visuals.</summary>
    private const int GrayVisual = 3;

    /// <summary>The preferred field index for a full-color visual.</summary>
    private const int ColorVisual = 4;

    /// <summary>The number of RGB channels.</summary>
    private const int Channels = 3;

    /// <summary>The maximum hexadecimal digits in an X11 channel.</summary>
    private const int MaximumHexadecimalDigits = 4;

    /// <summary>The number of bits in a hexadecimal digit.</summary>
    private const int HexadecimalBits = 4;

    /// <summary>The shift of the blue channel in RGBA8888.</summary>
    private const int BlueShift = 16;

    /// <summary>The number of bits in an eight-bit channel.</summary>
    private const int ChannelBits = 8;

    /// <summary>The opaque alpha contribution to a packed color.</summary>
    private const uint Opaque = 0xFF000000;

    /// <summary>Finds the best understood drawable color, preferring the full-color visual.</summary>
    /// <param name="fields">The color record after its symbol.</param>
    /// <returns>The packed little-endian RGBA pixel.</returns>
    /// <exception cref="InvalidDataException">None of the visual fields can provide a color.</exception>
    internal static uint Read(ReadOnlySpan<byte> fields)
    {
        Span<Range> choices = stackalloc Range[ColorVisual + 1];
        ReadChoices(fields, choices);
        for (var visual = ColorVisual; visual >= MonochromeVisual; visual--)
        {
            var value = fields[choices[visual]].TrimEnd(" \t"u8);
            if (!value.IsEmpty && TryParse(value, out var color))
            {
                return color;
            }
        }

        throw new InvalidDataException("An XPM palette row has no recognized drawable color.");
    }

    /// <summary>Packs three 8-bit channels as an opaque little-endian RGBA pixel.</summary>
    /// <param name="red">The red channel.</param>
    /// <param name="green">The green channel.</param>
    /// <param name="blue">The blue channel.</param>
    /// <returns>The opaque pixel.</returns>
    internal static uint Pack(uint red, uint green, uint blue) => Opaque | (blue << BlueShift) | (green << ChannelBits) | red;

    /// <summary>Collects field ranges without splitting multiword color names.</summary>
    /// <param name="source">The palette fields.</param>
    /// <param name="choices">The range assigned to each visual, including the symbolic field.</param>
    /// <exception cref="InvalidDataException">The first field's key is not recognized.</exception>
    private static void ReadChoices(ReadOnlySpan<byte> source, Span<Range> choices)
    {
        choices.Clear();
        var remaining = source;
        var visual = Key(XpmWords.Take(ref remaining));
        if (visual < 0)
        {
            throw new InvalidDataException("An XPM palette row starts with an unknown color key.");
        }

        remaining = XpmWords.TrimStart(remaining);
        var start = source.Length - remaining.Length;
        while (!remaining.IsEmpty)
        {
            var end = source.Length - remaining.Length;
            var next = Key(XpmWords.Take(ref remaining));
            remaining = XpmWords.TrimStart(remaining);
            if (next < 0 || end == start)
            {
                continue;
            }

            choices[visual] = start..end;
            start = source.Length - remaining.Length;
            visual = next;
        }

        choices[visual] = start..source.Length;
    }

    /// <summary>Maps a standard color key to its preference order.</summary>
    /// <param name="word">The potential key.</param>
    /// <returns>The preference index or -1 for a color name word.</returns>
    private static int Key(ReadOnlySpan<byte> word)
    {
        if (word.Length == 1)
        {
            return word[0] switch
            {
                (byte)'c' => ColorVisual,
                (byte)'g' => GrayVisual,
                (byte)'m' => MonochromeVisual,
                (byte)'s' => 0,
                _ => -1,
            };
        }

        return word.SequenceEqual("g4"u8) ? FourLevelVisual : -1;
    }

    /// <summary>Resolves transparent, numeric, or named X11 colors.</summary>
    /// <param name="value">The color specification.</param>
    /// <param name="color">The resolved RGBA pixel.</param>
    /// <returns>Whether the color was understood.</returns>
    private static bool TryParse(ReadOnlySpan<byte> value, out uint color)
    {
        color = 0;
        if (Ascii.EqualsIgnoreCase(value, "none"u8))
        {
            return true;
        }

        if (value.StartsWith("#"u8))
        {
            return TryHashColor(value[1..], out color);
        }

        return value.StartsWith("rgb:"u8)
            ? TryRedGreenBlueColor(value["rgb:"u8.Length..], out color)
            : XpmNamedColors.TryGet(value, out color);
    }

    /// <summary>Reads equal-width hexadecimal channels using the X11 high-bit convention.</summary>
    /// <param name="value">The digits after the hash prefix.</param>
    /// <param name="color">The resolved RGBA pixel.</param>
    /// <returns>Whether the digits match a supported width.</returns>
    private static bool TryHashColor(ReadOnlySpan<byte> value, out uint color)
    {
        color = 0;
        var digits = value.Length / Channels;
        if (digits is < 1 or > MaximumHexadecimalDigits || value.Length != digits * Channels)
        {
            return false;
        }

        if (!TryHexadecimal(value[..digits], out var red)
            || !TryHexadecimal(value.Slice(digits, digits), out var green)
            || !TryHexadecimal(value[(digits * (Channels - 1))..], out var blue))
        {
            return false;
        }

        var shift = ChannelBits - (digits * HexadecimalBits);
        color = Pack(Shift(red, shift), Shift(green, shift), Shift(blue, shift));
        return true;
    }

    /// <summary>Reads independently scaled hexadecimal channels.</summary>
    /// <param name="value">The channels following the rgb prefix.</param>
    /// <param name="color">The resolved RGBA pixel.</param>
    /// <returns>Whether all three channels are valid.</returns>
    private static bool TryRedGreenBlueColor(ReadOnlySpan<byte> value, out uint color)
    {
        color = 0;
        var first = value.IndexOf((byte)'/');
        var last = value.LastIndexOf((byte)'/');
        if (first < 0 || last <= first)
        {
            return false;
        }

        if (!TryScaledChannel(value[..first], out var red)
            || !TryScaledChannel(value[(first + 1)..last], out var green)
            || !TryScaledChannel(value[(last + 1)..], out var blue))
        {
            return false;
        }

        color = Pack(red, green, blue);
        return true;
    }

    /// <summary>Scales a 1- to 4-digit RGB channel into the RGBA8 output range.</summary>
    /// <param name="value">The channel digits.</param>
    /// <param name="channel">The scaled channel.</param>
    /// <returns>Whether the digits specify a channel.</returns>
    private static bool TryScaledChannel(ReadOnlySpan<byte> value, out uint channel)
    {
        if (!TryHexadecimal(value, out channel))
        {
            return false;
        }

        channel = ((channel * ushort.MaxValue) / ((1U << (value.Length * HexadecimalBits)) - 1)) >> ChannelBits;
        return true;
    }

    /// <summary>Reads a channel's hexadecimal digits.</summary>
    /// <param name="source">The ASCII digits.</param>
    /// <param name="value">The parsed integer channel.</param>
    /// <returns>Whether all digits are hexadecimal.</returns>
    private static bool TryHexadecimal(ReadOnlySpan<byte> source, out uint value) =>
        Utf8Parser.TryParse(source, out value, out var consumed, 'X')
        && source.Length <= MaximumHexadecimalDigits && consumed == source.Length;

    /// <summary>Moves the supplied channel's high bits into an 8-bit sample.</summary>
    /// <param name="channel">The written channel bits.</param>
    /// <param name="shift">The distance to the top of an 8-bit sample.</param>
    /// <returns>The channel sample.</returns>
    private static uint Shift(uint channel, int shift) => shift >= 0 ? channel << shift : channel >> -shift;
}
