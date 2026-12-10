// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>
/// Up to 256 opaque colours, and optionally one clear entry, that an image is mapped to. This is the shape a GIF or indexed PNG
/// stores: pixels are either fully opaque or fully clear. It never changes once made.
/// </summary>
[DebuggerDisplay("ImagePalette {Count} colours, clear {HasClear}")]
public sealed class ImagePalette
{
    /// <summary>The most entries a palette holds.</summary>
    internal const int MostEntries = 256;

    /// <summary>The opaque colours as straight RGBA words, red in the lowest byte.</summary>
    private readonly uint[] _colors;

    /// <summary>Initializes a new instance of the <see cref="ImagePalette"/> class.</summary>
    /// <param name="colors">The opaque colours.</param>
    /// <param name="hasClear">Whether the palette has a clear entry.</param>
    internal ImagePalette(uint[] colors, bool hasClear)
    {
        _colors = colors;
        HasClear = hasClear;
    }

    /// <summary>Gets the largest number of entries, counting the clear entry.</summary>
    public static int MaximumCount => MostEntries;

    /// <summary>Gets the number of entries, counting the clear entry.</summary>
    public int Count => _colors.Length + (HasClear ? 1 : 0);

    /// <summary>Gets a value indicating whether the palette has a clear entry, used for pixels less than half opaque.</summary>
    public bool HasClear { get; }

    /// <summary>Gets the opaque colours as straight RGBA words, red in the lowest byte.</summary>
    public ReadOnlySpan<uint> Colors => _colors;

    /// <summary>Makes a palette from chosen colours; each colour's alpha is ignored and taken as opaque.</summary>
    /// <param name="colors">The colours, from 1 to <see cref="MaximumCount"/> less one if <paramref name="hasClear"/>.</param>
    /// <param name="hasClear">Whether to add a clear entry.</param>
    /// <returns>The palette.</returns>
    /// <exception cref="ArgumentOutOfRangeException">There are no colours or too many.</exception>
    public static ImagePalette Create(ReadOnlySpan<ImageColor> colors, bool hasClear)
    {
        ArgumentOutOfRangeException.ThrowIfZero(colors.Length, nameof(colors));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(colors.Length, MostEntries - (hasClear ? 1 : 0), nameof(colors));
        var words = new uint[colors.Length];
        for (var index = 0; index < words.Length; index++)
        {
            words[index] = (colors[index] with { Alpha = byte.MaxValue }).PremultipliedWord;
        }

        return new(words, hasClear);
    }
}
