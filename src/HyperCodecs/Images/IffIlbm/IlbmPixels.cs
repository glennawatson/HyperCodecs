// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.IffIlbm;

/// <summary>Converts complete ILBM scanlines into straight-alpha RGBA.</summary>
internal static class IlbmPixels
{
    /// <summary>The number of bytes in a CMAP entry.</summary>
    private const int ColorComponents = 3;

    /// <summary>The green byte's bit offset in packed RGB.</summary>
    private const int GreenShift = IlbmHeader.BitsPerByte;

    /// <summary>The blue byte's bit offset in packed RGB.</summary>
    private const int BlueShift = GreenShift + IlbmHeader.BitsPerByte;

    /// <summary>The alpha byte's bit offset above packed RGB.</summary>
    private const int AlphaShift = BlueShift + IlbmHeader.BitsPerByte;

    /// <summary>The count of high bits reserved for HAM commands.</summary>
    private const int HamControlBits = 2;

    /// <summary>The size of the color payload in a HAM6 command.</summary>
    private const int Ham6DataBits = 4;

    /// <summary>The HAM command that changes blue.</summary>
    private const int HamBlue = 1;

    /// <summary>The HAM command that changes red.</summary>
    private const int HamRed = 2;

    /// <summary>The bit selecting the half-bright palette bank.</summary>
    private const int HalfBrightBit = 0x20;

    /// <summary>Clears the low bit of each channel before a shared right shift.</summary>
    private const uint HalfBrightMask = 0xFEFEFE;

    /// <summary>The mask for checking cancellation after each group of 256 pixels.</summary>
    private const int CancellationIntervalMask = 0xFF;

    /// <summary>Decodes colors and alpha from one uncompressed scanline.</summary>
    /// <param name="planes">The word-aligned plane rows followed by any mask.</param>
    /// <param name="pixels">One packed RGBA scanline.</param>
    /// <param name="raster">The color mode, dimensions and palette.</param>
    /// <param name="cancellationToken">Cancels pixel conversion.</param>
    internal static void ConvertRow(ReadOnlySpan<byte> planes, Span<byte> pixels, IlbmRaster raster, CancellationToken cancellationToken)
    {
        var header = raster.Header;
        var colorPlanes = planes[..(header.ColorPlanes * header.PlaneBytes)];
        var mask = planes[colorPlanes.Length..];
        var previous = GetPaletteColor(raster.Palette, 0, 1);
        var x = 0;
        if (Vector128.IsHardwareAccelerated && header.ColorPlanes <= IlbmPlaneCodes.VectorPlaneLimit)
        {
            x = ConvertBlocks(colorPlanes, mask, pixels, raster, ref previous, cancellationToken);
        }

        ConvertTail(colorPlanes, mask, pixels, raster, x, previous, cancellationToken);
    }

    /// <summary>Converts the complete eight-pixel blocks of a row without changing their order.</summary>
    /// <param name="colorPlanes">The row's color planes.</param>
    /// <param name="mask">The mask plane, when present.</param>
    /// <param name="pixels">One packed RGBA scanline.</param>
    /// <param name="raster">The color mode, dimensions and palette.</param>
    /// <param name="previous">The color held between neighboring pixels.</param>
    /// <param name="cancellationToken">Cancels pixel conversion.</param>
    /// <returns>The number of pixels written.</returns>
    private static int ConvertBlocks(ReadOnlySpan<byte> colorPlanes, ReadOnlySpan<byte> mask, Span<byte> pixels, IlbmRaster raster, ref uint previous, CancellationToken cancellationToken)
    {
        var blockCount = raster.Header.Size.Width / IlbmHeader.BitsPerByte;
        var planeBytes = raster.Header.PlaneBytes;
        var x = 0;
        Span<ushort> codes = stackalloc ushort[IlbmHeader.BitsPerByte];
        for (var block = 0; block < blockCount; block++)
        {
            CheckCancellation(x, cancellationToken);
            IlbmPlaneCodes.ReadBlock(colorPlanes[block..], planeBytes).CopyTo(codes);
            foreach (var code in codes)
            {
                previous = WritePixel(mask, pixels, raster, x, code, previous);
                x++;
            }
        }

        return x;
    }

    /// <summary>Converts the row with scalar reads where the block kernel does not apply.</summary>
    /// <param name="colorPlanes">The row's color planes.</param>
    /// <param name="mask">The mask plane, when present.</param>
    /// <param name="pixels">One packed RGBA scanline.</param>
    /// <param name="raster">The color mode, dimensions and palette.</param>
    /// <param name="start">The first pixel not converted by the block kernel.</param>
    /// <param name="previous">The held color at the start of the scalar segment.</param>
    /// <param name="cancellationToken">Cancels pixel conversion.</param>
    private static void ConvertTail(ReadOnlySpan<byte> colorPlanes, ReadOnlySpan<byte> mask, Span<byte> pixels, IlbmRaster raster, int start, uint previous, CancellationToken cancellationToken)
    {
        var planeBytes = raster.Header.PlaneBytes;
        for (var x = start; x < raster.Header.Size.Width; x++)
        {
            CheckCancellation(x, cancellationToken);
            var byteOffset = x / IlbmHeader.BitsPerByte;
            var shift = (IlbmHeader.BitsPerByte - 1) - (x % IlbmHeader.BitsPerByte);
            var code = IlbmPlaneCodes.ReadPixel(colorPlanes[byteOffset..], planeBytes, shift);
            previous = WritePixel(mask, pixels, raster, x, code, previous);
        }
    }

    /// <summary>Checks cancellation at regular intervals even for very wide scanlines.</summary>
    /// <param name="x">The horizontal position.</param>
    /// <param name="cancellationToken">Cancels pixel conversion.</param>
    private static void CheckCancellation(int x, CancellationToken cancellationToken)
    {
        if ((x & CancellationIntervalMask) != 0)
        {
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>Applies the color and masking modes and writes one straight-alpha pixel.</summary>
    /// <param name="mask">The mask plane, when present.</param>
    /// <param name="pixels">One packed RGBA scanline.</param>
    /// <param name="raster">The color mode, dimensions and palette.</param>
    /// <param name="x">The pixel's horizontal position.</param>
    /// <param name="code">The assembled source value.</param>
    /// <param name="previous">The color held by HAM before writing this pixel.</param>
    /// <returns>The RGB value to hold for the next pixel.</returns>
    private static uint WritePixel(ReadOnlySpan<byte> mask, Span<byte> pixels, IlbmRaster raster, int x, int code, uint previous)
    {
        var color = GetColor(code, previous, raster);
        BinaryPrimitives.WriteUInt32LittleEndian(pixels[(x * ImageSize.PixelBytes)..], color | ((uint)GetAlpha(mask, x, code, raster.Header) << AlphaShift));
        return color;
    }

    /// <summary>Interprets a pixel code using the raster's color mode.</summary>
    /// <param name="code">The value assembled from the source planes.</param>
    /// <param name="previous">The previous packed RGB value for HAM.</param>
    /// <param name="raster">The raster layout and palette.</param>
    /// <returns>The packed RGB value.</returns>
    private static uint GetColor(int code, uint previous, IlbmRaster raster) => raster.ColorMode switch
    {
        IlbmColorMode.RedGreenBlue => (uint)code,
        IlbmColorMode.HoldAndModify => GetHamColor(code, previous, raster.Header.ColorPlanes - HamControlBits, raster.Palette),
        IlbmColorMode.ExtraHalfBright => GetHalfBrightColor(code, raster.Palette),
        _ => GetPaletteColor(raster.Palette, code, 1 << raster.Header.ColorPlanes),
    };

    /// <summary>Looks up the base color and applies the half-bright bit.</summary>
    /// <param name="code">The six-bit palette index and brightness flag.</param>
    /// <param name="palette">The source palette triplets.</param>
    /// <returns>The packed RGB value.</returns>
    private static uint GetHalfBrightColor(int code, ReadOnlySpan<byte> palette)
    {
        var color = GetPaletteColor(palette, code & (HalfBrightBit - 1), HalfBrightBit);
        return (code & HalfBrightBit) == 0 ? color : (color & HalfBrightMask) >> 1;
    }

    /// <summary>Looks up a new palette color or modifies one component of the held color.</summary>
    /// <param name="code">The combined HAM command and data bits.</param>
    /// <param name="previous">The packed color carried from the preceding pixel.</param>
    /// <param name="dataBits">The number of bits below the command.</param>
    /// <param name="palette">The source palette triplets.</param>
    /// <returns>The packed RGB value.</returns>
    private static uint GetHamColor(int code, uint previous, int dataBits, ReadOnlySpan<byte> palette)
    {
        var paletteSize = 1 << dataBits;
        var value = code & (paletteSize - 1);
        var command = code >> dataBits;
        if (command == 0)
        {
            return GetPaletteColor(palette, value, paletteSize);
        }

        var shift = command switch
        {
            HamBlue => BlueShift,
            HamRed => 0,
            _ => GreenShift,
        };

        if (dataBits == Ham6DataBits)
        {
            return ReplaceComponent(previous, (uint)((value << Ham6DataBits) | value), byte.MaxValue, shift);
        }

        // AGA HAM8 replaces only the high six bits of the selected component.
        var lowBits = IlbmHeader.BitsPerByte - dataBits;
        return ReplaceComponent(previous, (uint)value << lowBits, (uint)byte.MaxValue & (uint)(-(1 << lowBits)), shift);
    }

    /// <summary>Changes the selected bits in a single color channel.</summary>
    /// <param name="color">The packed color to preserve outside the masked bits.</param>
    /// <param name="value">The new component bits.</param>
    /// <param name="mask">The bits to replace within the component.</param>
    /// <param name="shift">The component's offset in the packed color.</param>
    /// <returns>The updated packed RGB value.</returns>
    private static uint ReplaceComponent(uint color, uint value, uint mask, int shift) => (color & ~(mask << shift)) | (value << shift);

    /// <summary>Looks up an index or falls back to a grayscale ramp.</summary>
    /// <param name="palette">The available palette triplets.</param>
    /// <param name="code">The index of the requested color.</param>
    /// <param name="paletteSize">The number of representable indices.</param>
    /// <returns>The packed RGB value.</returns>
    private static uint GetPaletteColor(ReadOnlySpan<byte> palette, int code, int paletteSize)
    {
        var index = code * ColorComponents;
        if (index <= palette.Length - ColorComponents)
        {
            return palette[index] | ((uint)palette[index + 1] << GreenShift) | ((uint)palette[index + (ColorComponents - 1)] << BlueShift);
        }

        var gray = (uint)(code * byte.MaxValue / Math.Max(1, paletteSize - 1));
        return gray | (gray << GreenShift) | (gray << BlueShift);
    }

    /// <summary>Gets the pixel's alpha or marks the pixel for a later lasso fill.</summary>
    /// <param name="mask">The mask plane, when present.</param>
    /// <param name="x">The pixel's horizontal position.</param>
    /// <param name="code">The unmodified source value for transparent-index matching.</param>
    /// <param name="header">The bitmap header.</param>
    /// <returns>The alpha value or a lasso candidate marker.</returns>
    private static byte GetAlpha(ReadOnlySpan<byte> mask, int x, int code, IlbmHeader header) => header.Mask switch
    {
        IlbmMask.Plane => GetMaskAlpha(mask, x),
        IlbmMask.TransparentIndex when code == header.TransparentIndex => 0,
        IlbmMask.Lasso when code == header.TransparentIndex => IlbmLasso.Candidate,
        _ => byte.MaxValue,
    };

    /// <summary>Maps the on-disk mask bit to an eight-bit alpha channel.</summary>
    /// <param name="mask">The mask plane.</param>
    /// <param name="x">The pixel's horizontal position.</param>
    /// <returns>Opaque for a set bit; otherwise, transparent.</returns>
    private static byte GetMaskAlpha(ReadOnlySpan<byte> mask, int x)
    {
        var shift = (IlbmHeader.BitsPerByte - 1) - (x % IlbmHeader.BitsPerByte);
        return ((mask[x / IlbmHeader.BitsPerByte] >> shift) & 1) == 0 ? (byte)0 : byte.MaxValue;
    }
}
