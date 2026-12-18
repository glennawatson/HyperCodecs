// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Pcx;

/// <summary>Builds a packed RGBA lookup table from PCX palette data.</summary>
internal static class PcxPalette
{
    /// <summary>The number of possible byte-sized palette indices.</summary>
    internal const int MaximumEntries = 256;

    /// <summary>The number of bytes in an RGB palette entry.</summary>
    private const int EntryBytes = 3;

    /// <summary>The start of the header palette.</summary>
    private const int HeaderOffset = 16;

    /// <summary>The number of entries in the header palette.</summary>
    private const int HeaderEntries = 16;

    /// <summary>The marker that precedes a trailing VGA palette.</summary>
    private const byte VgaMarker = 0x0C;

    /// <summary>The trailing VGA palette size including the marker.</summary>
    private const int VgaLength = 1 + (MaximumEntries * EntryBytes);

    /// <summary>The bit count in a four-colour index.</summary>
    private const int CgaDepth = 2;

    /// <summary>The shift that extracts the upper nibble of the CGA background byte.</summary>
    private const int CgaBackgroundShift = 4;

    /// <summary>The alternate CGA palette selector.</summary>
    private const byte CgaPaletteFlag = 0x40;

    /// <summary>The monochrome colour-burst selector.</summary>
    private const byte CgaMonochromeFlag = 0x80;

    /// <summary>The high-intensity CGA colour selector.</summary>
    private const byte CgaBrightFlag = 0x20;

    /// <summary>The unused low bits of the CGA background byte.</summary>
    private const byte CgaBackgroundMask = 0x0F;

    /// <summary>The unused low bits of the CGA foreground byte.</summary>
    private const byte CgaForegroundMask = 0x1F;

    /// <summary>The number of bytes represented by two RGB entries.</summary>
    private const int CgaPrefixBytes = EntryBytes * 2;

    /// <summary>The shift from the red byte to green.</summary>
    private const int GreenShift = 8;

    /// <summary>The shift from the red byte to blue.</summary>
    private const int BlueShift = 16;

    /// <summary>The upper byte that supplies an opaque alpha channel.</summary>
    private const uint OpaqueAlpha = 0xFF000000;

    /// <summary>Gets the standard IBM EGA palette in RGB byte order.</summary>
    private static ReadOnlySpan<byte> DefaultEga =>
    [
        0x00, 0x00, 0x00, 0x00, 0x00, 0xAA, 0x00, 0xAA, 0x00, 0x00, 0xAA, 0xAA,
        0xAA, 0x00, 0x00, 0xAA, 0x00, 0xAA, 0xAA, 0x55, 0x00, 0xAA, 0xAA, 0xAA,
        0x55, 0x55, 0x55, 0x55, 0x55, 0xFF, 0x55, 0xFF, 0x55, 0x55, 0xFF, 0xFF,
        0xFF, 0x55, 0x55, 0xFF, 0x55, 0xFF, 0xFF, 0xFF, 0x55, 0xFF, 0xFF, 0xFF,
    ];

    /// <summary>Builds the palette and returns the end of the compressed pixel data.</summary>
    /// <param name="source">The complete encoded PCX.</param>
    /// <param name="header">The validated PCX header.</param>
    /// <param name="destination">Storage for the packed palette entries.</param>
    /// <returns>The pixel payload limit, excluding the trailing palette when present.</returns>
    internal static int Prepare(ReadOnlySpan<byte> source, PcxHeader header, Span<uint> destination)
    {
        if (header.IsTrueColor)
        {
            return source.Length;
        }

        if (header.BitsPerPlane == PcxHeader.ByteDepth)
        {
            return PrepareVga(source, header, destination);
        }

        PrepareHeader(source.Slice(HeaderOffset, HeaderEntries * EntryBytes), header, destination);
        return source.Length;
    }

    /// <summary>Converts the trailer palette or uses an explicitly grayscale ramp.</summary>
    /// <param name="source">The complete encoded PCX.</param>
    /// <param name="header">The validated PCX header.</param>
    /// <param name="destination">Storage for the packed palette entries.</param>
    /// <returns>The pixel payload limit.</returns>
    /// <exception cref="InvalidDataException">The file requires a palette but has no VGA trailer.</exception>
    private static int PrepareVga(ReadOnlySpan<byte> source, PcxHeader header, Span<uint> destination)
    {
        var paletteOffset = source.Length - VgaLength;
        if (header.Version == PcxHeader.VgaVersion && paletteOffset >= PcxHeader.Length && source[paletteOffset] == VgaMarker)
        {
            CopyRedGreenBlue(source[(paletteOffset + 1)..], destination);
            return paletteOffset;
        }

        if (!header.IsGrayscale)
        {
            throw new InvalidDataException("The indexed PCX image has no trailing VGA palette.");
        }

        for (var index = 0; index < MaximumEntries; index++)
        {
            var value = (byte)index;
            destination[index] = Pack(value, value, value);
        }

        return source.Length;
    }

    /// <summary>Chooses the palette stored in the header or the matching IBM hardware palette.</summary>
    /// <param name="source">The header palette bytes.</param>
    /// <param name="header">The validated PCX header.</param>
    /// <param name="destination">Storage for the packed palette entries.</param>
    private static void PrepareHeader(ReadOnlySpan<byte> source, PcxHeader header, Span<uint> destination)
    {
        var depth = header.BitsPerPlane * header.PlaneCount;
        var active = source[..((1 << depth) * EntryBytes)];
        if (depth == 1 && (!header.HasCustomPalette || !active.ContainsAnyExcept((byte)0)))
        {
            destination[0] = OpaqueAlpha;
            destination[1] = uint.MaxValue;
        }
        else if (header.BitsPerPlane == CgaDepth && UsesCgaFlags(active))
        {
            PrepareCga(active, destination);
        }
        else
        {
            CopyRedGreenBlue(header.HasCustomPalette ? active : DefaultEga[..active.Length], destination);
        }
    }

    /// <summary>Distinguishes legacy CGA flag bytes from a four-entry RGB palette.</summary>
    /// <param name="source">The four entries stored in the header.</param>
    /// <returns>Whether only CGA fields were populated.</returns>
    private static bool UsesCgaFlags(ReadOnlySpan<byte> source) =>
        !source[1..EntryBytes].ContainsAnyExcept((byte)0)
        && !source[(EntryBytes + 1)..].ContainsAnyExcept((byte)0)
        && (source[0] & CgaBackgroundMask) == 0
        && (source[EntryBytes] & CgaForegroundMask) == 0;

    /// <summary>Resolves IBM CGA colour and intensity selectors into RGB entries.</summary>
    /// <param name="source">The header palette bytes.</param>
    /// <param name="destination">Storage for the four packed palette entries.</param>
    private static void PrepareCga(ReadOnlySpan<byte> source, Span<uint> destination)
    {
        ReadOnlySpan<byte> selectors = [0x02, 0x04, 0x06, 0x03, 0x05, 0x07, 0x03, 0x04, 0x07];
        var flags = source[EntryBytes];
        var offset = (flags & CgaPaletteFlag) != 0 ? EntryBytes : 0;
        if ((flags & CgaMonochromeFlag) != 0)
        {
            offset = CgaPrefixBytes;
        }

        const int BrightIndex = 8;
        var intensity = (flags & CgaBrightFlag) != 0 ? BrightIndex : 0;
        destination[0] = ReadRedGreenBlue(DefaultEga[((source[0] >> CgaBackgroundShift) * EntryBytes)..]);
        for (var index = 0; index < EntryBytes; index++)
        {
            destination[index + 1] = ReadRedGreenBlue(DefaultEga[((selectors[offset + index] + intensity) * EntryBytes)..]);
        }
    }

    /// <summary>Copies RGB triplets into the packed pixel palette.</summary>
    /// <param name="source">The RGB triplets to convert.</param>
    /// <param name="destination">The packed palette entries.</param>
    private static void CopyRedGreenBlue(ReadOnlySpan<byte> source, Span<uint> destination)
    {
        var entries = source.Length / EntryBytes;
        for (var index = 0; index < entries; index++)
        {
            destination[index] = ReadRedGreenBlue(source[(index * EntryBytes)..]);
        }
    }

    /// <summary>Reads one triplet into a packed opaque pixel.</summary>
    /// <param name="source">At least one RGB triplet.</param>
    /// <returns>A pixel in little-endian RGBA order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint ReadRedGreenBlue(ReadOnlySpan<byte> source) => Pack(source[0], source[1], source[sizeof(ushort)]);

    /// <summary>Packs three channels and opaque alpha into an RGBA word.</summary>
    /// <param name="red">The red channel.</param>
    /// <param name="green">The green channel.</param>
    /// <param name="blue">The blue channel.</param>
    /// <returns>A pixel in little-endian RGBA order.</returns>
    private static uint Pack(byte red, byte green, byte blue) => red | ((uint)green << GreenShift) | ((uint)blue << BlueShift) | OpaqueAlpha;
}
