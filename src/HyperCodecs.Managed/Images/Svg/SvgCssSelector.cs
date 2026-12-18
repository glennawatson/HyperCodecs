// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Svg;

/// <summary>A type, identifier and class selector with optional child or descendant relations.</summary>
/// <param name="Parts">The compounds in document order, from ancestors to the element.</param>
/// <param name="Specificity">The specificity to use in the author cascade.</param>
internal sealed record SvgCssSelector(SvgCssSelectorPart[] Parts, SvgCssSpecificity Specificity)
{
    /// <summary>Matches a selector against the currently open elements in the source XML.</summary>
    /// <param name="path">The source ancestry ending at the element being styled.</param>
    /// <returns>True when the compound and its ancestor conditions match.</returns>
    internal bool Matches(ReadOnlySpan<SvgCssElement> path)
    {
        if (path.Length < Parts.Length || !Parts[^1].Matches(path[^1]))
        {
            return false;
        }

        return Parts.Length == 1 || MatchAncestors(path, Parts);
    }

    /// <summary>Propagates viable matches toward the root so nested descendant conditions do not backtrack exponentially.</summary>
    /// <param name="path">The open ancestors and candidate element.</param>
    /// <param name="parts">The selector compounds.</param>
    /// <returns>Whether at least one chain matches all the compounds.</returns>
    private static bool MatchAncestors(ReadOnlySpan<SvgCssElement> path, ReadOnlySpan<SvgCssSelectorPart> parts)
    {
        Span<bool> reachable = stackalloc bool[SvgXmlCursor.MaximumDepth + 1];
        var last = path.Length - 1;
        reachable[..last].Clear();
        reachable[last] = true;
        for (var part = parts.Length - 1; part > 0; part--)
        {
            Step(reachable[..(last + 1)], path, parts[part - 1], parts[part].DirectParent);
            last--;
        }

        return reachable[..(last + 1)].Contains(true);
    }

    /// <summary>Determines which ancestors can match the next compound to the left.</summary>
    /// <param name="reachable">The current candidates, overwritten with the strictly shallower candidates.</param>
    /// <param name="path">The source element path.</param>
    /// <param name="part">The compound to test.</param>
    /// <param name="direct">Whether only the immediate parent can match.</param>
    private static void Step(Span<bool> reachable, ReadOnlySpan<SvgCssElement> path, in SvgCssSelectorPart part, bool direct)
    {
        var next = reachable[^1];
        var descendant = false;
        for (var depth = reachable.Length - 1; depth > 0;)
        {
            depth--;
            descendant |= next;
            var permitted = direct ? next : descendant;
            next = reachable[depth];
            reachable[depth] = permitted && part.Matches(path[depth]);
        }
    }
}
