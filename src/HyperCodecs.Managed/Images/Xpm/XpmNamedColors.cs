// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Text;

namespace HyperCodecs.Images.Xpm;

/// <summary>Looks up device RGB values without relying on the host's X server.</summary>
internal static class XpmNamedColors
{
    /// <summary>The maximum normalized name that can fit in the built-in table.</summary>
    private const int MaximumNameLength = 20;

    /// <summary>The number of hexadecimal digits at the end of each entry.</summary>
    private const int RedGreenBlueDigits = 6;

    /// <summary>The shift for the red channel in an RGB hexadecimal value.</summary>
    private const int RedShift = 16;

    /// <summary>The shift for the green channel in an RGB hexadecimal value.</summary>
    private const int GreenShift = 8;

    /// <summary>Finds a named X11 color without allocating a string.</summary>
    /// <param name="name">The color name, with arbitrary case and word spacing.</param>
    /// <param name="color">The packed RGBA pixel.</param>
    /// <returns>Whether the database defines the name.</returns>
    internal static bool TryGet(ReadOnlySpan<byte> name, out uint color)
    {
        Span<byte> normalized = stackalloc byte[MaximumNameLength];
        var count = Normalize(name, normalized);
        color = 0;
        if (count <= 0 || !TryFind(normalized[..count], out var redGreenBlue))
        {
            return false;
        }

        color = XpmColors.Pack(redGreenBlue >> RedShift, (redGreenBlue >> GreenShift) & byte.MaxValue, redGreenBlue & byte.MaxValue);
        return true;
    }

    /// <summary>Folds case and strips spaces for comparison with the X11 table.</summary>
    /// <param name="name">The original color name.</param>
    /// <param name="normalized">The destination for the normalized ASCII name.</param>
    /// <returns>The byte count, or -1 if the name cannot match.</returns>
    private static int Normalize(ReadOnlySpan<byte> name, Span<byte> normalized)
    {
        var count = 0;
        foreach (var character in name)
        {
            if (character is (byte)' ' or (byte)'\t')
            {
                continue;
            }

            if (count == normalized.Length || !char.IsAsciiLetterOrDigit((char)character))
            {
                return -1;
            }

            normalized[count] = (byte)char.ToLowerInvariant((char)character);
            count++;
        }

        return count;
    }

    /// <summary>Searches the immutable RGB database in ordinal name order.</summary>
    /// <param name="name">The normalized color name.</param>
    /// <param name="redGreenBlue">The packed RGB value of the entry.</param>
    /// <returns>Whether an exact name exists.</returns>
    private static bool TryFind(ReadOnlySpan<byte> name, out uint redGreenBlue)
    {
        var offsets = X11RedGreenBlueTable.Offsets;
        var data = X11RedGreenBlueTable.Entries;
        var low = 0;
        var high = offsets.Length - 1;
        while (low < high)
        {
            var middle = (int)(((uint)low + (uint)high) >> 1);
            var start = offsets[middle];
            var end = offsets[middle + 1];
            var entry = data[start..end].TrimEnd((byte)'\n');
            var comparison = name.SequenceCompareTo(entry[..^RedGreenBlueDigits]);
            if (comparison == 0)
            {
                return Utf8Parser.TryParse(entry[^RedGreenBlueDigits..], out redGreenBlue, out _, 'X');
            }

            if (comparison < 0)
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }

        redGreenBlue = 0;
        return false;
    }
}
