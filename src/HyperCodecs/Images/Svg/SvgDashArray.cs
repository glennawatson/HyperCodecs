// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Svg;

/// <summary>The validated style value for an SVG stroke pattern without copying its XML text.</summary>
/// <param name="Source">The original presentation value.</param>
/// <param name="Count">The number of dash and gap tokens before repeating an odd list.</param>
internal readonly record struct SvgDashArray(ReadOnlyMemory<char> Source, int Count)
{
    /// <summary>Gets the number of painted intervals in the even-length repeated pattern.</summary>
    internal int IntervalCount => (Count & 1) == 0 ? Count >> 1 : Count;

    /// <summary>Validates a new SVG dasharray, preserving the inherited pattern if the declaration is invalid.</summary>
    /// <param name="source">The trimmed property value.</param>
    /// <param name="fallback">The inherited pattern.</param>
    /// <returns>The written or inherited pattern.</returns>
    internal static SvgDashArray Read(ReadOnlyMemory<char> source, SvgDashArray fallback)
    {
        var remaining = source.Span;
        if (remaining is "none" or "initial")
        {
            return default;
        }

        var count = 0;
        while (TryTake(ref remaining, out var token) && SvgDashLength.TryRead(token, out var length) && length.Value >= 0)
        {
            count++;
            if (remaining.IsEmpty)
            {
                return new(source, count);
            }
        }

        return fallback;
    }

    /// <summary>Reads a token separated by CSS whitespace or one optional comma.</summary>
    /// <param name="source">The remainder of the trimmed declaration.</param>
    /// <param name="token">Receives one numeric value with its optional unit.</param>
    /// <returns>True unless the next token is missing.</returns>
    internal static bool TryTake(ref ReadOnlySpan<char> source, out ReadOnlySpan<char> token)
    {
        var end = source.IndexOfAny(" \t\r\n\f,");
        if (end < 0)
        {
            token = source;
            source = default;
            return !token.IsEmpty;
        }

        token = source[..end];
        source = source[end..].TrimStart();
        if (!source.IsEmpty && source[0] == ',')
        {
            source = source[1..].TrimStart();
            return !source.IsEmpty && !token.IsEmpty;
        }

        return !token.IsEmpty;
    }
}
