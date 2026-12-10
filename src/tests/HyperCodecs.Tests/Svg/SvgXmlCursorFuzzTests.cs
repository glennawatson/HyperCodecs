// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Security;
using System.Text;
using System.Xml;
using CsCheck;
using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests.Svg;

/// <summary>
/// Checks that values copied out of System.Xml into pooled blocks match what <see cref="XmlReader.GetAttribute(string)"/> returns,
/// across block boundaries, and stay intact while later values are read.
/// </summary>
public sealed class SvgXmlCursorFuzzTests
{
    /// <summary>The generated cases per property.</summary>
    private const int Cases = 200;

    /// <summary>The longest generated value, past the first block of 1,024 characters.</summary>
    private const int LongestValue = 3000;

    /// <summary>The deepest generated ancestry.</summary>
    private const int DeepestAncestry = 40;

    /// <summary>The longest generated id or class, so a deep ancestry outgrows the first 256-character buffer.</summary>
    private const int LongestName = 200;

    /// <summary>The characters values are drawn from, including ones XML must escape.</summary>
    private const string Alphabet = "ab09 ,.#&<>\"'-_";

    /// <summary>Checks every attribute read through the cursor equals the reader's own string, after all of them have been read.</summary>
    [Test]
    public void TryAttribute_ManyValues_MatchGetAttributeAndStayIntact() =>
        Value(LongestValue).Array[1, 12].Sample(MatchesAttributes, seed: "0Aw3Km9pLq2x", iter: Cases, threads: 1);

    /// <summary>Checks the selector ancestry keeps every open element's id and classes while the buffer grows.</summary>
    [Test]
    public void StylePath_DeepAncestry_KeepsEveryIdAndClass() =>
        Gen.Select(Value(LongestName), Value(LongestName), static (identifier, classes) => new AncestorNames(identifier, classes))
            .Array[1, DeepestAncestry]
            .Sample(MatchesAncestry, seed: "7Rk2Tz4bWm1c", iter: Cases, threads: 1);

    /// <summary>Checks a style element's text and CDATA nodes are kept as one contiguous run.</summary>
    [Test]
    public void KeepValue_StyleNodes_JoinInOrder() =>
        Value(LongestValue).Array[1, 6].Sample(JoinsStyleText, seed: "3Hc8Vn5qJd0e", iter: Cases, threads: 1);

    /// <summary>Generates a value up to the given length.</summary>
    /// <param name="longest">The longest value.</param>
    /// <returns>The generator.</returns>
    private static Gen<string> Value(int longest) => Gen.String[Gen.Char[Alphabet], 0, longest];

    /// <summary>Reads every attribute through a cursor, then compares them all with a second reader.</summary>
    /// <param name="values">The attribute values.</param>
    /// <returns>Whether every value matches.</returns>
    private static bool MatchesAttributes(string[] values)
    {
        var markup = new StringBuilder("<svg xmlns=\"http://www.w3.org/2000/svg\"");
        for (var index = 0; index < values.Length; index++)
        {
            _ = markup.Append(" a").Append(index).Append("=\"").Append(SecurityElement.Escape(values[index])).Append('"');
        }

        var bytes = Encoding.UTF8.GetBytes(markup.Append("/>").ToString());
        using var reads = new SvgRenderReads();
        using var cursor = SvgMarkup.Open(bytes, reads, CancellationToken.None);
        var read = new ReadOnlyMemory<char>[values.Length];
        for (var index = 0; index < values.Length; index++)
        {
            read[index] = cursor.Attribute($"a{index}");
        }

        using var reference = XmlReader.Create(new MemoryStream(bytes));
        _ = reference.MoveToContent();
        for (var index = 0; index < values.Length; index++)
        {
            if (!read[index].Span.SequenceEqual(reference.GetAttribute($"a{index}")))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Nests one element per ancestor and checks the deepest element's whole ancestry.</summary>
    /// <param name="ancestors">The id and classes of each level.</param>
    /// <returns>Whether every level's names match.</returns>
    private static bool MatchesAncestry(AncestorNames[] ancestors)
    {
        var markup = new StringBuilder("<svg xmlns=\"http://www.w3.org/2000/svg\">");
        foreach (var (identifier, classes) in ancestors)
        {
            _ = markup.Append("<g id=\"").Append(SecurityElement.Escape(identifier)).Append("\" class=\"").Append(SecurityElement.Escape(classes)).Append("\">");
        }

        for (var index = 0; index < ancestors.Length; index++)
        {
            _ = markup.Append("</g>");
        }

        using var reads = new SvgRenderReads();
        using var cursor = SvgMarkup.Open(Encoding.UTF8.GetBytes(markup.Append("</svg>").ToString()), reads, CancellationToken.None);
        cursor.TrackStyles();
        for (var index = 0; index < ancestors.Length; index++)
        {
            _ = cursor.Read();
        }

        var path = cursor.StylePath;
        if (path.Length != ancestors.Length + 1)
        {
            return false;
        }

        for (var index = 0; index < ancestors.Length; index++)
        {
            var entry = path[index + 1];
            if (!entry.Identifier.Span.SequenceEqual(ancestors[index].Identifier) || !entry.Classes.Span.SequenceEqual(ancestors[index].Classes))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Writes the pieces as alternating CDATA and text nodes and checks the kept run joins them.</summary>
    /// <param name="pieces">The node texts.</param>
    /// <returns>Whether the joined text matches.</returns>
    private static bool JoinsStyleText(string[] pieces)
    {
        var markup = new StringBuilder("<svg xmlns=\"http://www.w3.org/2000/svg\"><style>");
        var expected = new StringBuilder();
        for (var index = 0; index < pieces.Length; index++)
        {
            // CDATA cannot hold "]]>", and the alphabet cannot form it, so each piece can go either way.
            var cdata = (index & 1) == 0;
            var piece = cdata ? pieces[index] : pieces[index].Trim();
            if (piece.Length == 0)
            {
                continue;
            }

            _ = cdata ? markup.Append("<![CDATA[").Append(piece).Append("]]>") : markup.Append(SecurityElement.Escape(piece));
            _ = expected.Append(piece);
        }

        using var reads = new SvgRenderReads();
        using var cursor = SvgMarkup.Open(Encoding.UTF8.GetBytes(markup.Append("</style></svg>").ToString()), reads, CancellationToken.None);
        _ = cursor.Read();
        var depth = cursor.Depth;
        ReadOnlyMemory<char> css = default;
        while (cursor.Read() && cursor.Depth > depth)
        {
            css = cursor.KeepValue(css);
        }

        return css.Span.SequenceEqual(expected.ToString());
    }

    /// <summary>The selector names of one generated ancestor.</summary>
    /// <param name="Identifier">The id attribute.</param>
    /// <param name="Classes">The class attribute.</param>
    private sealed record AncestorNames(string Identifier, string Classes);
}
