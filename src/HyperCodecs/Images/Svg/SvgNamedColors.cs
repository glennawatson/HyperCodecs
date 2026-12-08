// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Text;

namespace HyperCodecs.Images.Svg;

/// <summary>Resolves the fixed sRGB colour keywords defined by SVG 1.1 and CSS Color 4.</summary>
internal static class SvgNamedColors
{
    /// <summary>The number of characters in the shortest keyword.</summary>
    private const int MinimumLength = 3;

    /// <summary>The number of characters in lightgoldenrodyellow.</summary>
    private const int MaximumLength = 20;

    /// <summary>Reads an ASCII case-insensitive colour keyword without allocating text.</summary>
    /// <param name="value">The XML or CSS value.</param>
    /// <param name="redGreenBlueAlpha">The packed straight-alpha colour.</param>
    /// <returns>True if the value is one of the fixed CSS colours.</returns>
    internal static bool TryRead(ReadOnlySpan<char> value, out uint redGreenBlueAlpha)
    {
        redGreenBlueAlpha = 0;
        if (value.Length is < MinimumLength or > MaximumLength)
        {
            return false;
        }

        Span<byte> name = stackalloc byte[value.Length];
        return Ascii.ToLower(value, name, out _) == OperationStatus.Done && TryFind(name, out redGreenBlueAlpha);
    }

    /// <summary>Searches only the sorted group with the exact byte length of the keyword.</summary>
    /// <param name="name">The name in lowercase ASCII.</param>
    /// <param name="redGreenBlueAlpha">The packed colour, or zero if the name is absent.</param>
    /// <returns>True if the group contains the name.</returns>
    private static bool TryFind(ReadOnlySpan<byte> name, out uint redGreenBlueAlpha)
    {
        var rows = SvgNamedColorData.Rows;
        var start = rows[name.Length];
        var offset = SvgNamedColorData.Offsets[name.Length];
        var names = SvgNamedColorData.Names;
        var low = (int)start;
        var high = rows[name.Length + 1] - 1;
        while (low <= high)
        {
            var middle = low + ((high - low) >>> 1);
            var position = offset + ((middle - start) * (name.Length + 1));
            var comparison = name.SequenceCompareTo(names.Slice(position, name.Length));
            if (comparison == 0)
            {
                redGreenBlueAlpha = SvgNamedColorData.Values[middle];
                return true;
            }

            if (comparison < 0)
            {
                high = middle - 1;
            }
            else
            {
                low = middle + 1;
            }
        }

        redGreenBlueAlpha = 0;
        return false;
    }
}
