// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Dds;

namespace HyperCodecs.Images.Ktx;

/// <summary>Resolves the OpenGL texel formats declared in KTX 1.</summary>
internal static class KtxGlFormats
{
    /// <summary>The OpenGL unsigned byte type.</summary>
    internal const uint UnsignedByte = 0x1401;

    /// <summary>The OpenGL RGBA transfer and base format.</summary>
    internal const uint Rgba = 0x1908;

    /// <summary>The OpenGL sRGB8 and alpha internal format.</summary>
    internal const uint Srgb8Alpha8 = 0x8C43;

    /// <summary>The OpenGL compressed sRGB and linear-alpha BC7 internal format.</summary>
    internal const uint Bc7Srgb = 0x8E8D;

    /// <summary>The specified unsigned short for this layout.</summary>
    private const uint UnsignedShort = 0x1403;

    /// <summary>The OpenGL enum value for the RGB layout.</summary>
    private const uint Rgb = 0x1907;

    /// <summary>The OpenGL enum value for the BGRA layout.</summary>
    private const uint Bgra = 0x80E1;

    /// <summary>Maps an OpenGL transfer type or compressed internal format to stored texels.</summary>
    /// <param name="type">The transfer type.</param>
    /// <param name="components">The component format.</param>
    /// <param name="internalFormat">The internal storage format.</param>
    /// <returns>The physical texel layout.</returns>
    /// <exception cref="InvalidDataException">An uncompressed layout is missing a required format identifier.</exception>
    internal static KtxPixelFormat Resolve(uint type, uint components, uint internalFormat)
    {
        if (type == 0 && components == 0)
        {
            return KtxPixelFormat.Compressed(ResolveBlocks(internalFormat));
        }

        if (type == 0 || components == 0 || internalFormat == 0)
        {
            throw new InvalidDataException("Invalid KTX 1 OpenGL format declaration.");
        }

        return type switch
        {
            UnsignedByte => KtxPixelFormat.Unpacked(ResolveChannels(components), 1),
            UnsignedShort => KtxPixelFormat.Unpacked(ResolveChannels(components), sizeof(ushort)),
            _ => KtxPixelFormat.Packed(ResolvePacked(type, components)),
        };
    }

    /// <summary>Resolves unpacked components using OpenGL's format enum.</summary>
    /// <param name="format">The OpenGL component format.</param>
    /// <returns>The unpacked component order.</returns>
    /// <exception cref="NotSupportedException">The component order is not supported.</exception>
    private static KtxChannels ResolveChannels(uint format) => format switch
    {
        0x1903 => KtxChannels.Red,
        0x8227 => KtxChannels.RedGreen,
        Rgb => KtxChannels.Rgb,
        0x80E0 => KtxChannels.Bgr,
        Rgba => KtxChannels.Rgba,
        Bgra => KtxChannels.Bgra,
        0x1906 => KtxChannels.Alpha,
        0x1909 => KtxChannels.Luminance,
        0x190A => KtxChannels.LuminanceAlpha,
        _ => throw new NotSupportedException("Unsupported KTX 1 component format."),
    };

    /// <summary>Resolves packed RGB(A) layouts in OpenGL's 16-bit transfer types.</summary>
    /// <param name="type">The OpenGL transfer type.</param>
    /// <param name="components">The component order.</param>
    /// <returns>The packed channel shifts and widths.</returns>
    /// <exception cref="NotSupportedException">The packed type and component order are not supported together.</exception>
    private static uint ResolvePacked(uint type, uint components)
    {
        if (components == Rgb)
        {
            return type switch
            {
                0x8363 => 0x000556B5,
                0x8364 => 0x00B55605,
                _ => throw new NotSupportedException("Unsupported packed KTX 1 RGB type."),
            };
        }

        if (components is not (Rgba or Bgra))
        {
            throw new NotSupportedException("Unsupported packed KTX 1 component format.");
        }

        const int RedBlueShift = 16;
        var fields = type switch
        {
            0x8033 => 0x044484C4U,
            0x8365 => 0xC4844404U,
            0x8034 => 0x011565B5U,
            0x8366 => 0xF1A55505U,
            _ => throw new NotSupportedException("Unsupported packed KTX 1 RGBA type."),
        };
        return components == Bgra
            ? (fields & 0xFF00FF00U) | ((fields & 0xFFU) << RedBlueShift) | ((fields & 0x00FF0000U) >> RedBlueShift)
            : fields;
    }

    /// <summary>Maps OpenGL S3TC, RGTC and BPTC identifiers to BC block encodings.</summary>
    /// <param name="format">The OpenGL compressed internal format.</param>
    /// <returns>The BC encoding.</returns>
    /// <exception cref="NotSupportedException">The compressed format is not a supported BC encoding.</exception>
    private static DdsBlockFormat ResolveBlocks(uint format) => format switch
    {
        0x83F0 or 0x8C4C => DdsBlockFormat.Bc1Rgb,
        0x83F1 or 0x8C4D => DdsBlockFormat.Bc1,
        0x83F2 or 0x8C4E => DdsBlockFormat.Bc2,
        0x83F3 or 0x8C4F => DdsBlockFormat.Bc3,
        0x8DBB => DdsBlockFormat.Bc4Unsigned,
        0x8DBC => DdsBlockFormat.Bc4Signed,
        0x8DBD => DdsBlockFormat.Bc5Unsigned,
        0x8DBE => DdsBlockFormat.Bc5Signed,
        0x8E8C or Bc7Srgb => DdsBlockFormat.Bc7,
        _ => throw new NotSupportedException("Unsupported KTX 1 compressed OpenGL format."),
    };
}
