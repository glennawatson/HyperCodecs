// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Svg;

/// <summary>The conditions applied to one element of a selector.</summary>
/// <param name="Name">The SVG type name, or null for any type.</param>
/// <param name="Identifier">The required identifier, if any.</param>
/// <param name="Classes">All required classes.</param>
/// <param name="Root">Whether this compound requires the document root.</param>
/// <param name="DirectParent">Whether the preceding compound must match the immediate parent.</param>
internal readonly record struct SvgCssSelectorPart(string? Name, string? Identifier, string[] Classes, bool Root, bool DirectParent)
{
    /// <summary>Tests the case-sensitive SVG selector conditions against a source element.</summary>
    /// <param name="element">The XML element's retained selector attributes.</param>
    /// <returns>True when all conditions match.</returns>
    internal bool Matches(in SvgCssElement element)
    {
        if ((Name is not null && Name != element.Name) || (Identifier is not null && (Identifier.Length == 0 || !element.Identifier.Span.SequenceEqual(Identifier)))
            || (Root && !element.IsDocumentRoot))
        {
            return false;
        }

        foreach (var required in Classes)
        {
            if (!ContainsClass(element.Classes.Span, required))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Tests a class token, not a substring of another class.</summary>
    /// <param name="classes">The original XML class attribute.</param>
    /// <param name="required">The case-sensitive CSS class identifier.</param>
    /// <returns>True when the required token occurs in the attribute.</returns>
    private static bool ContainsClass(ReadOnlySpan<char> classes, ReadOnlySpan<char> required)
    {
        foreach (var range in classes.SplitAny(" \t\r\n\f"))
        {
            if (classes[range].SequenceEqual(required))
            {
                return true;
            }
        }

        return false;
    }
}
