// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks the SVG name table keeps System.Xml's contract: one string per name, whichever way it is asked.</summary>
public sealed class SvgNameTableTests
{
    /// <summary>The generated cases.</summary>
    private const int Cases = 500;

    /// <summary>A name inside the vocabulary.</summary>
    private const string KnownName = "rect";

    /// <summary>A name outside the vocabulary.</summary>
    private const string OtherName = "data-shape";

    /// <summary>The spaces around the known name in the character buffer.</summary>
    private const string Padding = "  ";

    /// <summary>Names inside the vocabulary, mixed into the generated ones so both paths are covered.</summary>
    private static readonly string[] KnownNames = ["svg", KnownName, "fill", "stroke-width", "viewBox", "http://www.w3.org/2000/svg", "xmlns", string.Empty];

    /// <summary>Lists the SVG vocabulary the table holds.</summary>
    /// <returns>Each name.</returns>
    public static IEnumerable<string> VocabularyNames() =>
    [
        string.Empty, "xml", "xmlns", "lang", "space", "http://www.w3.org/XML/1998/namespace", "http://www.w3.org/2000/xmlns/",
        "http://www.w3.org/2000/svg", "http://www.w3.org/1999/xlink",
        "svg", "g", "a", "defs", "use", "symbol", "switch", "title", "desc", "metadata", "style", "script", "foreignObject", "image",
        "rect", "circle", "ellipse", "line", "polyline", "polygon", "path", "clipPath", "linearGradient", "radialGradient", "stop",
        "id", "class", "href", "type", "media", "version", "viewBox", "preserveAspectRatio", "transform", "x", "y", "width", "height",
        "rx", "ry", "cx", "cy", "r", "x1", "y1", "x2", "y2", "fx", "fy", "fr", "d", "points", "pathLength", "offset", "gradientUnits",
        "gradientTransform", "spreadMethod", "clipPathUnits", "color", "opacity", "display", "visibility", "overflow", "fill",
        "fill-opacity", "fill-rule", "stroke", "stroke-width", "stroke-opacity", "stroke-linecap", "stroke-linejoin",
        "stroke-miterlimit", "stroke-dasharray", "stroke-dashoffset", "clip-path", "clip-rule", "stop-color", "stop-opacity",
    ];

    /// <summary>Answers a vocabulary name as one shared string, from characters or from a string, in any table.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Add_VocabularyName_IsTheSameStringInEveryTable()
    {
        var first = new SvgNameTable();
        var second = new SvgNameTable();
        var characters = (Padding + KnownName + Padding).ToCharArray();

        var fromCharacters = first.Add(characters, Padding.Length, KnownName.Length);
        var fromString = second.Add(KnownName.AsSpan().ToString());

        await Assert.That(fromCharacters).IsEqualTo(KnownName);
        await Assert.That(ReferenceEquals(fromCharacters, fromString)).IsTrue();
        await Assert.That(ReferenceEquals(first.Get(KnownName), fromCharacters)).IsTrue();
    }

    /// <summary>Finds every vocabulary name, including ones that share a first slot, as the one string all tables share.</summary>
    /// <param name="name">A vocabulary name.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(VocabularyNames))]
    public async Task Add_EachVocabularyName_IsSharedBetweenTables(string name)
    {
        var characters = name.ToCharArray();

        var first = new SvgNameTable().Add(characters, 0, characters.Length);
        var second = new SvgNameTable().Add(name.AsSpan().ToString());

        await Assert.That(first).IsEqualTo(name);
        await Assert.That(ReferenceEquals(first, second)).IsTrue();
    }

    /// <summary>Makes an unknown name once per table, and reports it missing before that.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Add_OtherName_IsMadeOncePerTable()
    {
        var table = new SvgNameTable();
        var characters = OtherName.ToCharArray();

        var before = table.Get(characters, 0, characters.Length);
        var added = table.Add(characters, 0, characters.Length);
        var again = table.Add(OtherName);

        await Assert.That(before).IsNull();
        await Assert.That(added).IsEqualTo(OtherName);
        await Assert.That(ReferenceEquals(added, again)).IsTrue();
        await Assert.That(new SvgNameTable().Get(OtherName)).IsNull();
    }

    /// <summary>Checks any sequence of names comes back as one string per distinct name, through every form of the table.</summary>
    [Test]
    public void AddAndGet_AnyNames_KeepOneStringPerName() =>
        Gen.OneOf(Gen.Int[0, KnownNames.Length - 1].Select(static index => KnownNames[index]), Gen.String[Gen.Char["abcxyz-:"], 0, 12])
            .Array[1, 40]
            .Sample(KeepsOneStringPerName, seed: "5Pq8Rs1tUv3w", iter: Cases, threads: 1);

    /// <summary>Adds the names in turn by characters and by string, and checks each answer against the first one given.</summary>
    /// <param name="names">The names.</param>
    /// <returns>Whether the table kept one string per name.</returns>
    private static bool KeepsOneStringPerName(string[] names)
    {
        var table = new SvgNameTable();
        var seen = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 0; index < names.Length; index++)
        {
            var name = names[index];
            var padded = $"<{name}>".ToCharArray();
            var atom = (index & 1) == 0 ? table.Add(padded, 1, name.Length) : table.Add(name.AsSpan().ToString());
            if (atom != name || (seen.TryGetValue(name, out var first) && !ReferenceEquals(first, atom)))
            {
                return false;
            }

            seen[name] = atom;
            if (!ReferenceEquals(table.Get(padded, 1, name.Length), atom) || !ReferenceEquals(table.Get(name), atom))
            {
                return false;
            }
        }

        return true;
    }
}
