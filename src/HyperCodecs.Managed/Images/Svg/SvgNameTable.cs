// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Xml;

namespace HyperCodecs.Images.Svg;

/// <summary>
/// The name table of one render's XML readers. System.Xml makes each element and attribute name into a single shared string
/// through its name table; a fresh table makes every name again, about 2 KB per render. Names of the SVG vocabulary come from a
/// fixed, read-only table shared by every render, so only names outside it are made, in a table created when first needed.
/// System.Xml offers no other way to share names, so this is the one class here that derives from a framework base.
/// </summary>
[DebuggerDisplay("SvgNameTable {_other is null ? 0 : 1} extra tables")]
internal sealed class SvgNameTable : XmlNameTable
{
    /// <summary>One less than the slot count, a power of two more than twice the vocabulary so probes stay short.</summary>
    private const int SlotMask = 255;

    /// <summary>The multiplier of the name hash.</summary>
    private const uint HashMultiplier = 31;

    /// <summary>The shift that folds the hash's higher bits into the slot bits.</summary>
    private const int HashFold = 8;

    /// <summary>The names System.Xml adds itself, and the SVG elements and attributes this renderer reads.</summary>
    private static readonly string[] Vocabulary =
    [
        string.Empty, "xml", "xmlns", "lang", "space", "http://www.w3.org/XML/1998/namespace", "http://www.w3.org/2000/xmlns/",
        SvgMarkup.Namespace, "http://www.w3.org/1999/xlink",
        "svg", "g", "a", "defs", "use", "symbol", "switch", "title", "desc", "metadata", "style", "script", "foreignObject", "image",
        "rect", "circle", "ellipse", "line", "polyline", "polygon", "path", "clipPath", "linearGradient", "radialGradient", "stop",
        "id", "class", "href", "type", "media", "version", "viewBox", "preserveAspectRatio", "transform", "x", "y", "width", "height",
        "rx", "ry", "cx", "cy", "r", "x1", "y1", "x2", "y2", "fx", "fy", "fr", "d", "points", "pathLength", "offset", "gradientUnits",
        "gradientTransform", "spreadMethod", "clipPathUnits", "color", "opacity", "display", "visibility", "overflow", "fill",
        "fill-opacity", "fill-rule", "stroke", "stroke-width", "stroke-opacity", "stroke-linecap", "stroke-linejoin",
        "stroke-miterlimit", "stroke-dasharray", "stroke-dashoffset", "clip-path", "clip-rule", "stop-color", "stop-opacity",
    ];

    /// <summary>
    /// The vocabulary, open-addressed by a cheap fixed hash; never changed after it is built. Measured against a dictionary,
    /// whose randomised string hash costs more for short names, and against a fresh NameTable, it is the fastest of the three.
    /// </summary>
    private static readonly string?[] Slots = Build();

    /// <summary>The names outside the vocabulary that this render's readers met, made on first need.</summary>
    private NameTable? _other;

    /// <inheritdoc/>
    public override string Add(char[] array, int offset, int length) =>
        Find(array.AsSpan(offset, length)) ?? (_other ??= new()).Add(array, offset, length);

    /// <inheritdoc/>
    public override string Add(string array) => Find(array) ?? (_other ??= new()).Add(array);

    /// <inheritdoc/>
    public override string? Get(char[] array, int offset, int length) => Find(array.AsSpan(offset, length)) ?? _other?.Get(array, offset, length);

    /// <inheritdoc/>
    public override string? Get(string array) => Find(array) ?? _other?.Get(array);

    /// <summary>Finds a name in the vocabulary.</summary>
    /// <param name="name">The name's characters.</param>
    /// <returns>The vocabulary's string for the name, or null when it is not in the vocabulary.</returns>
    private static string? Find(ReadOnlySpan<char> name)
    {
        // The table is never full, so an empty slot always ends the probe.
        var slot = Hash(name);
        while (Slots[slot] is { } atom && !name.SequenceEqual(atom))
        {
            slot = (slot + 1) & SlotMask;
        }

        return Slots[slot];
    }

    /// <summary>Hashes a name to its first slot.</summary>
    /// <param name="name">The name's characters.</param>
    /// <returns>The slot index.</returns>
    private static int Hash(ReadOnlySpan<char> name)
    {
        var hash = (uint)name.Length;
        foreach (var character in name)
        {
            hash = (hash * HashMultiplier) + character;
        }

        return (int)((hash ^ (hash >> HashFold)) & SlotMask);
    }

    /// <summary>Places each vocabulary name in its slot.</summary>
    /// <returns>The slots.</returns>
    private static string?[] Build()
    {
        var slots = new string?[SlotMask + 1];
        foreach (var name in Vocabulary)
        {
            var slot = Hash(name);
            while (slots[slot] is { } taken && !string.Equals(taken, name, StringComparison.Ordinal))
            {
                slot = (slot + 1) & SlotMask;
            }

            slots[slot] = name;
        }

        return slots;
    }
}
