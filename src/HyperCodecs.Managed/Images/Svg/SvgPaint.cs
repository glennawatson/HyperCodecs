// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Svg;

/// <summary>A solid SVG paint or a reference with a fallback colour.</summary>
/// <param name="Color">The fixed colour when currentColor is not requested.</param>
/// <param name="Current">Whether to use the element's inherited colour.</param>
/// <param name="Reference">The optional local paint-server identifier.</param>
internal readonly record struct SvgPaint(SvgColor Color, bool Current, ReadOnlyMemory<char> Reference)
{
    /// <summary>Validates a packed colour or a URL with an optional supported fallback.</summary>
    /// <param name="text">The trimmed CSS paint.</param>
    /// <returns>Whether the paint may participate in the cascade.</returns>
    internal static bool IsSupportedCssValue(ReadOnlySpan<char> text)
    {
        if (!text.StartsWith("url(", StringComparison.Ordinal))
        {
            return IsSolid(text);
        }

        var end = text.IndexOf(')');
        if (end <= "url(".Length)
        {
            return false;
        }

        var remaining = text[(end + 1)..].TrimStart();
        return remaining.IsEmpty || IsSolid(remaining);
    }

    /// <summary>Reads a solid paint or a local paint server with an optional fallback.</summary>
    /// <param name="value">The CSS paint value.</param>
    /// <param name="fallback">The style to retain when the value cannot be parsed.</param>
    /// <returns>The specified paint, or the fallback.</returns>
    internal static SvgPaint Read(ReadOnlyMemory<char> value, SvgPaint fallback)
    {
        var text = value.Span;
        if (text.StartsWith("url(", StringComparison.Ordinal))
        {
            var end = text.IndexOf(')');
            if (end < 0)
            {
                return fallback;
            }

            var target = value["url(".Length..end].Trim().Trim("'\"");
            var solid = Solid(text[(end + 1)..].TrimStart(), default);
            return target.Length > 1 && target.Span[0] == '#' ? solid with { Reference = target[1..] } : solid;
        }

        return Solid(text, fallback);
    }

    /// <summary>Resolves deferred currentColor after style inheritance and overrides.</summary>
    /// <param name="current">The graphic's inherited colour.</param>
    /// <returns>The resolved colour.</returns>
    internal SvgColor Resolve(SvgColor current) => Current ? current : Color;

    /// <summary>Checks a solid paint without altering the fallback used to render it.</summary>
    /// <param name="value">The proposed colour or paint keyword.</param>
    /// <returns>True for a supported paint.</returns>
    private static bool IsSolid(ReadOnlySpan<char> value) => value is "none" or "transparent" or "currentColor" || SvgColor.TryRead(value, out _);

    /// <summary>Reads a colour, a deferred currentColor or an absent paint.</summary>
    /// <param name="value">The solid paint syntax.</param>
    /// <param name="fallback">The paint used for unrecognized syntax.</param>
    /// <returns>The resolved colour value or a deferred currentColor.</returns>
    private static SvgPaint Solid(ReadOnlySpan<char> value, SvgPaint fallback) =>
        value switch
        {
            "none" or "transparent" => default,
            "currentColor" => new(default, true, default),
            _ => SvgColor.TryRead(value, out var color) ? new(color, false, default) : fallback,
        };
}
