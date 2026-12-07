// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Svg;

/// <summary>A usable declaration in the SVG author cascade.</summary>
/// <param name="Property">The supported property.</param>
/// <param name="Value">The trimmed property value.</param>
/// <param name="Important">Whether the declaration has an important flag.</param>
internal readonly record struct SvgCssDeclaration(SvgStyle.Property Property, ReadOnlyMemory<char> Value, bool Important)
{
    /// <summary>The longest name that the presentation style table accepts.</summary>
    private const int MaximumName = 24;

    /// <summary>Reads one supported declaration and consumes the following semicolon, if any.</summary>
    /// <param name="remaining">The remaining declarations in the style block.</param>
    /// <param name="declaration">The parsed value, or an empty result for malformed or unknown properties.</param>
    /// <returns>True when there were characters left to consume.</returns>
    internal static bool Read(ref ReadOnlyMemory<char> remaining, out SvgCssDeclaration declaration)
    {
        declaration = default;
        if (remaining.IsEmpty)
        {
            return false;
        }

        var end = SvgCssSyntax.Boundary(remaining.Span, ";");
        var item = remaining[..end];
        remaining = end == remaining.Length ? default : remaining[(end + 1)..];
        var colon = SvgCssSyntax.Boundary(item.Span, ":");
        if (colon < item.Length)
        {
            var name = SvgCssSyntax.WithoutComments(item[..colon]).Span.Trim();
            var property = FindProperty(name);
            if (property != SvgStyle.Property.Other)
            {
                declaration = ReadValue(property, item[(colon + 1)..]);
            }
        }

        return true;
    }

    /// <summary>Normalizes CSS property names without changing XML presentation attribute matching.</summary>
    /// <param name="name">The CSS property identifier.</param>
    /// <returns>The supported presentation property.</returns>
    private static SvgStyle.Property FindProperty(ReadOnlySpan<char> name)
    {
        if (name.Contains('\\'))
        {
            var index = 0;
            if (!SvgCssSelectorParser.StartsIdentifier(name) || SvgCssSelectorParser.ReadName(name, ref index) is not { } decoded || index != name.Length)
            {
                return SvgStyle.Property.Other;
            }

            name = decoded;
        }

        if (name.Length > MaximumName)
        {
            return SvgStyle.Property.Other;
        }

        Span<char> lower = stackalloc char[name.Length];
        for (var index = 0; index < name.Length; index++)
        {
            lower[index] = char.ToLowerInvariant(name[index]);
        }

        return SvgStyle.FindProperty(lower);
    }

    /// <summary>Separates a trailing important flag and rejects values the renderer cannot apply.</summary>
    /// <param name="property">The presentation property.</param>
    /// <param name="source">The value and optional important flag.</param>
    /// <returns>The valid declaration, or an empty result.</returns>
    private static SvgCssDeclaration ReadValue(SvgStyle.Property property, ReadOnlyMemory<char> source)
    {
        var value = SvgCssSyntax.WithoutComments(source).Trim();
        var punctuation = SvgCssSyntax.Boundary(value.Span, "!");
        var important = punctuation < value.Length;
        if (important)
        {
            if (!value.Span[(punctuation + 1)..].Trim().Equals("important", StringComparison.OrdinalIgnoreCase))
            {
                return default;
            }

            value = value[..punctuation].TrimEnd();
        }

        return SvgStyle.IsSupportedCssValue(property, value) ? new(property, value, important) : default;
    }
}
