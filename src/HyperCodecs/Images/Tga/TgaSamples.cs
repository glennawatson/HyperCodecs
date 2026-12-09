// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Tga;

/// <summary>Interprets the encoded samples as straight-alpha RGBA bytes.</summary>
internal readonly ref struct TgaSamples
{
    /// <summary>The number of bits per component in packed RGB555.</summary>
    private const int PackedColorBits = 5;

    /// <summary>The offset of the red channel in a packed colour word.</summary>
    private const int PackedRedShift = PackedColorBits * sizeof(ushort);

    /// <summary>The bit mask of one packed colour component.</summary>
    private const int PackedComponentMask = (1 << PackedColorBits) - 1;

    /// <summary>The high attribute bit of a packed colour word.</summary>
    private const int PackedAlphaMask = 1 << TgaHeader.RedGreenBlue555Depth;

    /// <summary>The byte offset of the red component in BGR or BGRA.</summary>
    private const int RedOffset = 2;

    /// <summary>The byte offset of the alpha component in BGRA.</summary>
    private const int AlphaOffset = 3;

    /// <summary>The encoded colour map.</summary>
    private readonly ReadOnlySpan<byte> _paletteData;

    /// <summary>The range of represented colours and their layout.</summary>
    private readonly TgaPalette _palette;

    /// <summary>The kind of image sample.</summary>
    private readonly int _kind;

    /// <summary>The stored sample bit depth.</summary>
    private readonly int _depth;

    /// <summary>The interpretation of stored alpha bits.</summary>
    private readonly TgaAlpha _alpha;

    /// <summary>Initializes a new instance of the <see cref="TgaSamples"/> struct.</summary>
    /// <param name="header">The raster and map layout.</param>
    /// <param name="alpha">The interpretation of attribute bits.</param>
    /// <param name="paletteData">The encoded colour map.</param>
    internal TgaSamples(in TgaHeader header, TgaAlpha alpha, ReadOnlySpan<byte> paletteData)
    {
        _paletteData = paletteData;
        _palette = header.Palette;
        _kind = header.Kind;
        _depth = header.PixelDepth;
        _alpha = alpha;
    }

    /// <summary>Gets whether the raster has byte-aligned true colour without premultiplied alpha.</summary>
    internal bool CanShuffle => _kind == TgaHeader.TrueColor && _depth >= TgaHeader.BlueGreenRedDepth && _alpha != TgaAlpha.Premultiplied;

    /// <summary>Gets whether the fourth byte of a true-colour sample holds straight alpha.</summary>
    internal bool HasStraightAlpha => _depth == TgaHeader.BlueGreenRedAlphaDepth && _alpha == TgaAlpha.Straight;

    /// <summary>Converts a complete sample to a word whose native byte order is RGBA.</summary>
    /// <param name="source">At least one complete image sample.</param>
    /// <returns>The packed RGBA value.</returns>
    internal uint Read(ReadOnlySpan<byte> source) => _kind switch
    {
        TgaHeader.Indexed => ReadIndexed(source),
        TgaHeader.Gray => ReadGray(source),
        _ => ReadColor(source, _depth, _alpha),
    };

    /// <summary>Converts an RGB555 or byte-aligned BGR sample to RGBA.</summary>
    /// <param name="source">The stored colour value.</param>
    /// <param name="depth">The number of meaningful sample bits.</param>
    /// <param name="alpha">The interpretation of attribute bits.</param>
    /// <returns>The packed RGBA value.</returns>
    private static uint ReadColor(ReadOnlySpan<byte> source, int depth, TgaAlpha alpha)
    {
        if (depth <= TgaHeader.WordBits)
        {
            return ReadPackedColor(source, depth, alpha);
        }

        var attribute = depth == TgaHeader.BlueGreenRedAlphaDepth && alpha != TgaAlpha.Opaque ? source[AlphaOffset] : byte.MaxValue;
        return Pack(source[RedOffset], source[1], source[0], attribute, alpha);
    }

    /// <summary>Expands packed BGR555 with an optional high alpha bit.</summary>
    /// <param name="source">The little-endian packed colour value.</param>
    /// <param name="depth">Whether the high bit is part of the stored sample.</param>
    /// <param name="alpha">The interpretation of attribute bits.</param>
    /// <returns>The packed RGBA value.</returns>
    private static uint ReadPackedColor(ReadOnlySpan<byte> source, int depth, TgaAlpha alpha)
    {
        var packed = BinaryPrimitives.ReadUInt16LittleEndian(source);
        var attribute = depth == TgaHeader.WordBits && alpha != TgaAlpha.Opaque && (packed & PackedAlphaMask) == 0
            ? 0
            : byte.MaxValue;
        return Pack(ExpandFiveBits(packed >> PackedRedShift), ExpandFiveBits(packed >> PackedColorBits), ExpandFiveBits(packed), attribute, alpha);
    }

    /// <summary>Replicates the upper bits to expand an RGB555 sample to eight bits.</summary>
    /// <param name="value">A value whose low five bits hold the sample.</param>
    /// <returns>The eight-bit intensity.</returns>
    private static int ExpandFiveBits(int value)
    {
        const int ExtensionBits = TgaHeader.ByteBits - PackedColorBits;
        value &= PackedComponentMask;
        return (value << ExtensionBits) | (value >> (PackedColorBits - ExtensionBits));
    }

    /// <summary>Produces a word whose in-memory byte order is straight RGBA.</summary>
    /// <param name="red">The red component.</param>
    /// <param name="green">The green component.</param>
    /// <param name="blue">The blue component.</param>
    /// <param name="alpha">The opacity.</param>
    /// <param name="mode">The interpretation of attribute bits.</param>
    /// <returns>The packed RGBA value.</returns>
    private static uint Pack(int red, int green, int blue, int alpha, TgaAlpha mode)
    {
        if (mode == TgaAlpha.Premultiplied && alpha < byte.MaxValue)
        {
            if (alpha == 0)
            {
                return 0;
            }

            red = PackedRedGreenBlueAlphaSamples.Unpremultiply(red, alpha);
            green = PackedRedGreenBlueAlphaSamples.Unpremultiply(green, alpha);
            blue = PackedRedGreenBlueAlphaSamples.Unpremultiply(blue, alpha);
        }

        var redGreenBlueAlpha = (uint)(red | (green << TgaHeader.ByteBits) | (blue << TgaHeader.WordBits) | (alpha << TgaHeader.BlueGreenRedDepth));
        return NativeWords.Reorder(redGreenBlueAlpha);
    }

    /// <summary>Looks up and converts a palette entry.</summary>
    /// <param name="source">The encoded index.</param>
    /// <returns>The packed RGBA value.</returns>
    /// <exception cref="InvalidDataException">The index has no corresponding palette entry.</exception>
    private uint ReadIndexed(ReadOnlySpan<byte> source)
    {
        var index = _depth == TgaHeader.ByteBits ? source[0] : BinaryPrimitives.ReadUInt16LittleEndian(source);
        var entry = index - _palette.FirstIndex;
        if ((uint)entry >= (uint)_palette.Count)
        {
            throw new InvalidDataException("TGA colour map index is out of range.");
        }

        return ReadColor(_paletteData[(entry * _palette.EntryBytes)..], _palette.Depth, _alpha);
    }

    /// <summary>Converts an intensity sample with optional alpha.</summary>
    /// <param name="source">The encoded grayscale sample.</param>
    /// <returns>The packed RGBA value.</returns>
    private uint ReadGray(ReadOnlySpan<byte> source)
    {
        var gray = source[0];
        var alpha = _depth == TgaHeader.WordBits && _alpha != TgaAlpha.Opaque ? source[1] : byte.MaxValue;
        return Pack(gray, gray, gray, alpha, _alpha);
    }
}
