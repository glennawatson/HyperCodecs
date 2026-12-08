// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Xpm;

/// <summary>The values for a single XPM image.</summary>
/// <param name="Size">The image dimensions.</param>
/// <param name="ColorCount">The number of palette records.</param>
/// <param name="SymbolLength">The byte count of a palette symbol.</param>
/// <param name="Hotspot">The optional cursor hotspot.</param>
/// <param name="HasExtensions">Whether the image has extension records.</param>
internal readonly record struct XpmHeader(ImageSize Size, int ColorCount, int SymbolLength, XpmHotspot? Hotspot, bool HasExtensions)
{
    /// <summary>Gets the required size of a packed symbol row.</summary>
    internal int RowLength => Size.Width * SymbolLength;

    /// <summary>Reads the values record and checks that its sizes fit the text and RGBA output.</summary>
    /// <param name="values">The unpacked values record.</param>
    /// <param name="sourceLength">The encoded file length.</param>
    /// <returns>The image values.</returns>
    /// <exception cref="InvalidDataException">The values are incomplete or inconsistent with the input size.</exception>
    internal static XpmHeader Read(ReadOnlySpan<byte> values, int sourceLength)
    {
        var size = new ImageSize(XpmWords.Number(XpmWords.Take(ref values)), XpmWords.Number(XpmWords.Take(ref values)));
        _ = size.RedGreenBlueAlphaByteCount;
        var colors = XpmWords.Number(XpmWords.Take(ref values));
        var symbolLength = XpmWords.Number(XpmWords.Take(ref values));
        if (!FitsSource(size, colors, symbolLength, sourceLength))
        {
            throw new InvalidDataException("The XPM palette or pixel rows cannot fit in the source.");
        }

        XpmHotspot? hotspot = null;
        var field = XpmWords.Take(ref values);
        if (!field.IsEmpty && !field.SequenceEqual("XPMEXT"u8))
        {
            hotspot = new(XpmWords.Number(field), XpmWords.Number(XpmWords.Take(ref values)));
            field = XpmWords.Take(ref values);
        }

        var extensions = field.SequenceEqual("XPMEXT"u8);
        if ((!field.IsEmpty && !extensions) || !XpmWords.Take(ref values).IsEmpty)
        {
            throw new InvalidDataException("Unexpected fields in the XPM header.");
        }

        return new(size, colors, symbolLength, hotspot, extensions);
    }

    /// <summary>Bounds declared palette symbols and row bytes by the available input.</summary>
    /// <param name="size">The image dimensions.</param>
    /// <param name="colors">The number of palette entries.</param>
    /// <param name="symbolLength">The number of bytes per symbol.</param>
    /// <param name="sourceLength">The length of the encoded image.</param>
    /// <returns>Whether the minimum pixel and palette bytes fit.</returns>
    private static bool FitsSource(ImageSize size, int colors, int symbolLength, int sourceLength) =>
        colors > 0 && symbolLength > 0 && ((size.Width * size.Height) + (long)colors) * symbolLength <= sourceLength;
}
