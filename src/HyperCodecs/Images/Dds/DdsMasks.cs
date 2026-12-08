// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Dds;

/// <summary>Describes channels in a little-endian packed pixel.</summary>
/// <param name="Bytes">The number of bytes occupied by each source pixel.</param>
/// <param name="Red">The bits occupied by red.</param>
/// <param name="Green">The bits occupied by green.</param>
/// <param name="Blue">The bits occupied by blue.</param>
/// <param name="Alpha">The bits occupied by alpha.</param>
internal readonly record struct DdsMasks(int Bytes, ulong Red, ulong Green, ulong Blue, ulong Alpha)
{
    /// <summary>The 8-bit red channel in a packed RGBA word.</summary>
    internal const ulong Red8 = 0x000000FF;

    /// <summary>The 8-bit green channel in a packed RGBA word.</summary>
    internal const ulong Green8 = 0x0000FF00;

    /// <summary>The 8-bit blue channel in a packed RGBA word.</summary>
    internal const ulong Blue8 = 0x00FF0000;

    /// <summary>The 8-bit alpha channel in a packed RGBA word.</summary>
    internal const ulong Alpha8 = 0xFF000000;

    /// <summary>The number of bytes in a packed 24-bit pixel.</summary>
    internal const int RedGreenBlue24Bytes = 3;

    /// <summary>Gets the canonical packed RGBA8 layout.</summary>
    internal static DdsMasks RedGreenBlueAlpha8 => new(ImageSize.PixelBytes, Red8, Green8, Blue8, Alpha8);

    /// <summary>Gets the canonical packed BGRA8 layout.</summary>
    internal static DdsMasks BlueGreenRedAlpha8 => new(ImageSize.PixelBytes, Blue8, Green8, Red8, Alpha8);

    /// <summary>Gets the canonical packed BGRX8 layout.</summary>
    internal static DdsMasks BlueGreenRedUnused8 => new(ImageSize.PixelBytes, Blue8, Green8, Red8, 0);

    /// <summary>Gets the canonical packed BGR24 layout.</summary>
    internal static DdsMasks BlueGreenRed24 => new(RedGreenBlue24Bytes, Blue8, Green8, Red8, 0);
}
