// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Text;
using System.Xml;

namespace HyperCodecs.Images.Svg;

/// <summary>The document-local author rules gathered without retaining XML elements.</summary>
internal sealed class SvgCssSheet
{
    /// <summary>The parsed rules in stylesheet order.</summary>
    private readonly Rule[] _rules;

    /// <summary>Initializes a new instance of the <see cref="SvgCssSheet"/> class.</summary>
    /// <param name="rules">The completed local stylesheet rules.</param>
    private SvgCssSheet(Rule[] rules) => _rules = rules;

    /// <summary>Reads local SVG style elements before painting so later rules can affect earlier elements.</summary>
    /// <param name="source">The encoded SVG or SVGZ document.</param>
    /// <param name="cancellationToken">Cancels collecting or parsing style elements.</param>
    /// <param name="definitions">The local reference map when collected in the same scan.</param>
    /// <returns>The applicable author stylesheet, or null if there are no supported rules.</returns>
    internal static SvgCssSheet? Read(ReadOnlyMemory<byte> source, CancellationToken cancellationToken, out Dictionary<string, SvgDefinition>? definitions)
    {
        definitions = null;
        if (!MayContainStyle(source.Span))
        {
            return null;
        }

        using var cursor = SvgMarkup.Open(source, cancellationToken);
        using var index = MayContainReferences(source.Span) ? new SvgDefinitionIndex() : null;
        index?.Record(cursor);
        var element = cursor.Element;
        List<Rule>? rules = null;
        while (cursor.Read())
        {
            index?.Record(cursor);
            if (!IsScreenStyle(element))
            {
                continue;
            }

            var css = ReadStyleText(cursor, index);
            AppendRules(css.AsMemory(), rules ??= [], 0, cancellationToken);
        }

        definitions = index?.Entries;
        return rules is { Count: > 0 } ? new([.. rules]) : null;
    }

    /// <summary>Adds declarations from matching rules in document and stylesheet order.</summary>
    /// <param name="path">The currently open source or instance elements.</param>
    /// <param name="cascade">The author declarations for the current element.</param>
    internal void Match(ReadOnlySpan<SvgCssElement> path, scoped ref SvgCssCascade cascade)
    {
        foreach (var rule in _rules)
        {
            if (!rule.Selector.Matches(path))
            {
                continue;
            }

            foreach (ref readonly var declaration in rule.Declarations.AsSpan())
            {
                cascade.Consider(declaration, rule.Selector.Specificity, inline: false);
            }
        }
    }

    /// <summary>Avoids a second XML scan when UTF-8 source cannot contain a style start tag.</summary>
    /// <param name="source">The original encoded document.</param>
    /// <returns>Whether scanning XML is necessary to rule out a stylesheet.</returns>
    private static bool MayContainStyle(ReadOnlySpan<byte> source)
    {
        if (source.StartsWith("\uFEFF"u8))
        {
            source = source["\uFEFF"u8.Length..];
        }

        source = source.TrimStart(" \t\r\n"u8);

        // Gzip, wide XML encodings, and declared alternate encodings need XML decoding to test the name.
        return source.IsEmpty || source[0] != (byte)'<' || source.StartsWith("<?xml"u8) || source.Contains((byte)0)
            || source.IndexOf("<style"u8) >= 0 || source.IndexOf(":style"u8) >= 0;
    }

    /// <summary>Tests whether the scan can usefully collect references alongside styles.</summary>
    /// <param name="source">The encoded document.</param>
    /// <returns>Whether the bytes contain a common reference marker.</returns>
    private static bool MayContainReferences(ReadOnlySpan<byte> source) =>
        // A missed byte hint only defers indexing until the first local reference.
        source.IndexOf("href"u8) >= 0 || source.IndexOf("url("u8) >= 0;

    /// <summary>Tests the reader node for applicable stylesheet text.</summary>
    /// <param name="element">The current XML node.</param>
    /// <returns>Whether the element supplies CSS for the screen.</returns>
    private static bool IsScreenStyle(XmlReader element)
    {
        if (element.NodeType != XmlNodeType.Element || element.LocalName != "style" || element.IsEmptyElement)
        {
            return false;
        }

        var type = element.GetAttribute("type");
        return (string.IsNullOrEmpty(type) || type.Equals("text/css", StringComparison.OrdinalIgnoreCase))
            && MatchesMedium(element.GetAttribute("media").AsSpan());
    }

    /// <summary>Matches unconditional screen media types.</summary>
    /// <param name="media">A comma-separated media list.</param>
    /// <returns>True for an omitted medium, screen or all.</returns>
    private static bool MatchesMedium(ReadOnlySpan<char> media)
    {
        if (media.Trim().IsEmpty)
        {
            return true;
        }

        foreach (var range in media.Split(','))
        {
            var medium = media[range].Trim();
            if (medium.Equals("screen", StringComparison.OrdinalIgnoreCase) || medium.Equals("all", StringComparison.OrdinalIgnoreCase)
                || medium.Equals("only screen", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reads a style element's text or CDATA without building nodes.</summary>
    /// <param name="cursor">The stream positioned on a nonempty style element.</param>
    /// <param name="index">Receives any reference targets encountered in the style element.</param>
    /// <returns>The element's CSS text.</returns>
    private static string ReadStyleText(SvgXmlCursor cursor, SvgDefinitionIndex? index)
    {
        var element = cursor.Element;
        var depth = element.Depth;
        string? first = null;
        StringBuilder? rest = null;
        while (cursor.Read())
        {
            index?.Record(cursor);
            if (element.Depth <= depth)
            {
                break;
            }

            if (!IsStyleText(element.NodeType))
            {
                continue;
            }

            if (first is null)
            {
                first = element.Value;
            }
            else
            {
                rest ??= new(first);
                _ = rest.Append(element.Value);
            }
        }

        return rest?.ToString() ?? first ?? string.Empty;
    }

    /// <summary>Recognizes text-bearing nodes in the style block.</summary>
    /// <param name="node">The XML cursor's node type.</param>
    /// <returns>True for text nodes and CDATA.</returns>
    private static bool IsStyleText(XmlNodeType node) => node is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace;

    /// <summary>Reads complete qualified rules and unconditional screen media blocks.</summary>
    /// <param name="css">The current style text or nested rule block.</param>
    /// <param name="rules">The author rules compiled so far.</param>
    /// <param name="depth">The nesting depth of conditional rules.</param>
    /// <param name="token">Cancels parsing.</param>
    private static void AppendRules(ReadOnlyMemory<char> css, List<Rule> rules, int depth, CancellationToken token)
    {
        var index = 0;
        while (index < css.Length)
        {
            token.ThrowIfCancellationRequested();
            _ = SvgCssSyntax.SkipTrivia(css.Span, ref index);
            var headLength = SvgCssSyntax.Boundary(css.Span[index..], "{;}");
            var opening = index + headLength;
            if (opening == css.Length)
            {
                return;
            }

            var preamble = css[index..opening];
            index = opening + 1;
            if (css.Span[opening] != '{')
            {
                continue;
            }

            var closing = index + SvgCssSyntax.Boundary(css.Span[index..], "}");
            var body = css[index..closing];
            AppendRule(preamble, body, rules, depth, token);
            index = closing < css.Length ? closing + 1 : css.Length;
        }
    }

    /// <summary>Dispatches qualified rules and the supported media at-rule.</summary>
    /// <param name="preamble">The selector list or at-rule header.</param>
    /// <param name="body">The declaration or rule block.</param>
    /// <param name="rules">The collected author rules.</param>
    /// <param name="depth">The nesting depth of conditional rules.</param>
    /// <param name="token">Cancels parsing.</param>
    private static void AppendRule(ReadOnlyMemory<char> preamble, ReadOnlyMemory<char> body, List<Rule> rules, int depth, CancellationToken token)
    {
        const string Media = "@media";
        var head = preamble.Span;
        if (!head.IsEmpty && head[0] == '@')
        {
            if (depth < SvgXmlCursor.MaximumDepth && head.Length > Media.Length && head.StartsWith(Media, StringComparison.OrdinalIgnoreCase)
                && SvgCssSyntax.IsSpace(head[Media.Length]) && MatchesMedium(head[Media.Length..]))
            {
                AppendRules(body, rules, depth + 1, token);
            }

            return;
        }

        var declarations = ParseDeclarations(body, token);
        if (declarations.Length != 0)
        {
            AppendSelectors(head, declarations, rules);
        }
    }

    /// <summary>Compiles declarations once per source rule, not once per matching element.</summary>
    /// <param name="body">The source declaration block.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The declarations this renderer can apply, in source order.</returns>
    private static SvgCssDeclaration[] ParseDeclarations(ReadOnlyMemory<char> body, CancellationToken token)
    {
        List<SvgCssDeclaration>? declarations = null;
        while (SvgCssDeclaration.Read(ref body, out var declaration))
        {
            token.ThrowIfCancellationRequested();
            if (declaration.Property != SvgStyle.Property.Other)
            {
                (declarations ??= []).Add(declaration);
            }
        }

        return declarations is null ? [] : [.. declarations];
    }

    /// <summary>Compiles a comma-separated selector list as one qualified rule.</summary>
    /// <param name="head">The selector list.</param>
    /// <param name="declarations">The shared declaration block.</param>
    /// <param name="rules">The rules in source order.</param>
    private static void AppendSelectors(ReadOnlySpan<char> head, SvgCssDeclaration[] declarations, List<Rule> rules)
    {
        var first = rules.Count;
        while (true)
        {
            var end = SvgCssSyntax.Boundary(head, ",");
            if (SvgCssSelectorParser.Read(head[..end]) is not { } selector)
            {
                // A top-level selector list is not forgiving: one invalid member invalidates the rule.
                rules.RemoveRange(first, rules.Count - first);
                return;
            }

            rules.Add(new(selector, declarations));
            if (end == head.Length)
            {
                return;
            }

            head = head[(end + 1)..];
        }
    }

    /// <summary>One selector and its shared declaration block.</summary>
    /// <param name="Selector">The selector to match.</param>
    /// <param name="Declarations">The compiled author declarations.</param>
    private readonly record struct Rule(SvgCssSelector Selector, SvgCssDeclaration[] Declarations);
}
