// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Pict;

/// <summary>Maps QuickDraw colors to packed RGBA output words.</summary>
internal static class PictColor
{
    /// <summary>The opaque black default foreground.</summary>
    internal const uint Black = 0xFF000000;

    /// <summary>The opaque white default background.</summary>
    internal const uint White = 0xFFFFFFFF;

    /// <summary>Selects the color channels without changing alpha.</summary>
    internal const uint RedGreenBlueMask = 0x00FFFFFF;

    /// <summary>The position of a green sample in a little-endian RGBA word.</summary>
    private const int GreenShift = 8;

    /// <summary>The position of a blue sample in a little-endian RGBA word.</summary>
    private const int BlueShift = 16;

    /// <summary>The position of the alpha sample in a little-endian RGBA word.</summary>
    private const int AlphaShift = 24;

    /// <summary>The sample width used by QuickDraw's RGB555 layouts.</summary>
    private const int ComponentBits = 5;

    /// <summary>The shift that places the five source bits at the top of an eight-bit sample.</summary>
    private const int ExpandHigh = 3;

    /// <summary>The shift that selects the top bits again for the low end of a sample.</summary>
    private const int ExpandLow = 2;

    /// <summary>Selects one RGB555 component.</summary>
    private const int ComponentMask = (1 << ComponentBits) - 1;

    /// <summary>Creates an opaque RGBA word.</summary>
    /// <param name="red">The red sample.</param>
    /// <param name="green">The green sample.</param>
    /// <param name="blue">The blue sample.</param>
    /// <returns>The color in little-endian byte order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint Pack(byte red, byte green, byte blue) => Pack(red, green, blue, byte.MaxValue);

    /// <summary>Creates a straight-alpha RGBA word.</summary>
    /// <param name="red">The red sample.</param>
    /// <param name="green">The green sample.</param>
    /// <param name="blue">The blue sample.</param>
    /// <param name="alpha">The opacity sample.</param>
    /// <returns>The color in little-endian byte order.</returns>
    internal static uint Pack(byte red, byte green, byte blue, byte alpha) =>
        red | ((uint)green << GreenShift) | ((uint)blue << BlueShift) | ((uint)alpha << AlphaShift);

    /// <summary>Converts a little-endian RGBA word to the byte order of memory on this host.</summary>
    /// <param name="color">The color in little-endian byte order.</param>
    /// <returns>The word whose bytes in memory are red, green, blue and alpha.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint ToNative(uint color) => BinaryPrimitives.ReadUInt32LittleEndian(MemoryMarshal.AsBytes(new ReadOnlySpan<uint>(in color)));

    /// <summary>Expands a direct-color QuickDraw word without using its unused high bit.</summary>
    /// <param name="pixel">The packed RGB555 pixel.</param>
    /// <returns>The opaque color.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint FromRedGreenBlue555(ushort pixel) =>
        Pack(Expand(pixel >> (ComponentBits * ExpandLow)), Expand(pixel >> ComponentBits), Expand(pixel));

    /// <summary>Converts one of the eight original QuickDraw system colors.</summary>
    /// <param name="color">The original graphics port color constant.</param>
    /// <returns>The opaque RGBA color.</returns>
    /// <exception cref="NotSupportedException">The value is not one of the eight original system colors.</exception>
    internal static uint FromQuickDraw(uint color) => color switch
    {
        0x1E => White,
        0x21 => Black,
        0x45 => 0xFF00FFFF,
        0x89 => 0xFFFF00FF,
        0xCD => 0xFF0000FF,
        0x111 => 0xFFFFFF00,
        0x155 => 0xFF00FF00,
        0x199 => 0xFFFF0000,
        _ => throw new NotSupportedException("Unrecognised QuickDraw system color."),
    };

    /// <summary>Expands one RGB555 component by repeating its top bits.</summary>
    /// <param name="value">The word shifted to put the component in its low bits.</param>
    /// <returns>The corresponding eight-bit sample.</returns>
    private static byte Expand(int value)
    {
        value &= ComponentMask;
        return (byte)((value << ExpandHigh) | (value >> ExpandLow));
    }
}
