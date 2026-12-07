// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Dds;

/// <summary>Identifies the encoded pixel layout and alpha interpretation.</summary>
/// <param name="Block">The block layout, or None for mask-based pixels.</param>
/// <param name="Masks">The uncompressed layout, if applicable.</param>
/// <param name="Alpha">The stored opacity convention.</param>
internal readonly record struct DdsStorage(DdsBlockFormat Block, DdsMasks Masks, DdsAlphaMode Alpha)
{
    /// <summary>The little-endian FourCC for a DDS_HEADER_DXT10.</summary>
    internal const uint Dx10 = 0x30315844;

    /// <summary>Gets whether the payload uses independently compressed blocks.</summary>
    internal bool IsCompressed => Block != DdsBlockFormat.None;

    /// <summary>Creates a storage description from an explicit legacy FourCC.</summary>
    /// <param name="code">The little-endian FourCC.</param>
    /// <returns>The compression and alpha conventions.</returns>
    /// <exception cref="NotSupportedException">The FourCC is unsupported or ambiguous.</exception>
    internal static DdsStorage FromFourCc(uint code)
    {
        const uint dxt1 = 0x31545844;
        const uint dxt2 = 0x32545844;
        const uint dxt3 = 0x33545844;
        const uint dxt4 = 0x34545844;
        const uint dxt5 = 0x35545844;
        const uint ati1 = 0x31495441;
        const uint ati2 = 0x32495441;
        const uint bc4u = 0x55344342;
        const uint bc4s = 0x53344342;
        const uint bc5u = 0x55354342;
        const uint bc5s = 0x53354342;
        return code switch
        {
            dxt1 => new(DdsBlockFormat.Bc1, default, DdsAlphaMode.Straight),
            dxt2 => new(DdsBlockFormat.Bc2, default, DdsAlphaMode.Premultiplied),
            dxt3 => new(DdsBlockFormat.Bc2, default, DdsAlphaMode.Straight),
            dxt4 => new(DdsBlockFormat.Bc3, default, DdsAlphaMode.Premultiplied),
            dxt5 => new(DdsBlockFormat.Bc3, default, DdsAlphaMode.Straight),
            ati1 or bc4u => new(DdsBlockFormat.Bc4Unsigned, default, DdsAlphaMode.Opaque),
            bc4s => new(DdsBlockFormat.Bc4Signed, default, DdsAlphaMode.Opaque),
            ati2 or bc5u => new(DdsBlockFormat.Bc5Unsigned, default, DdsAlphaMode.Opaque),
            bc5s => new(DdsBlockFormat.Bc5Signed, default, DdsAlphaMode.Opaque),
            _ => throw new NotSupportedException("The DDS FourCC is unsupported."),
        };
    }

    /// <summary>Creates the block or channel layout indicated by the DXGI format.</summary>
    /// <param name="format">The format from DDS_HEADER_DXT10.</param>
    /// <param name="alpha">The alpha convention from DDS_HEADER_DXT10.</param>
    /// <returns>The complete storage description.</returns>
    internal static DdsStorage FromDxgi(DdsDxgi format, DdsAlphaMode alpha)
    {
        var blocks = format switch
        {
            DdsDxgi.Bc1 or DdsDxgi.Bc1Srgb => alpha == DdsAlphaMode.Opaque ? DdsBlockFormat.Bc1Rgb : DdsBlockFormat.Bc1,
            DdsDxgi.Bc2 or DdsDxgi.Bc2Srgb => DdsBlockFormat.Bc2,
            DdsDxgi.Bc3 or DdsDxgi.Bc3Srgb => DdsBlockFormat.Bc3,
            DdsDxgi.Bc4Unsigned => DdsBlockFormat.Bc4Unsigned,
            DdsDxgi.Bc4Signed => DdsBlockFormat.Bc4Signed,
            DdsDxgi.Bc5Unsigned => DdsBlockFormat.Bc5Unsigned,
            DdsDxgi.Bc5Signed => DdsBlockFormat.Bc5Signed,
            DdsDxgi.Bc7 or DdsDxgi.Bc7Srgb => DdsBlockFormat.Bc7,
            _ => DdsBlockFormat.None,
        };
        return blocks == DdsBlockFormat.None ? new(blocks, DxgiMasks(format), alpha) : new(blocks, default, alpha);
    }

    /// <summary>Translates common typed UNORM DXGI formats to packed channel masks.</summary>
    /// <param name="format">The typed DXGI format.</param>
    /// <returns>The fields within one little-endian pixel.</returns>
    /// <exception cref="NotSupportedException">The DXGI format is unsupported.</exception>
    private static DdsMasks DxgiMasks(DdsDxgi format) => format switch
    {
        DdsDxgi.Rgba8 or DdsDxgi.Rgba8Srgb => DdsMasks.Rgba8,
        DdsDxgi.Bgra8 or DdsDxgi.Bgra8Srgb => DdsMasks.Bgra8,
        DdsDxgi.Bgrx8 or DdsDxgi.Bgrx8Srgb => DdsMasks.Bgrx8,
        DdsDxgi.Rgba16 => new(sizeof(ulong), 0x000000000000FFFF, 0x00000000FFFF0000, 0x0000FFFF00000000, 0xFFFF000000000000),
        DdsDxgi.Rgb10A2 => new(sizeof(uint), 0x000003FF, 0x000FFC00, 0x3FF00000, 0xC0000000),
        DdsDxgi.Rg16 => new(sizeof(uint), 0x0000FFFF, 0xFFFF0000, 0, 0),
        DdsDxgi.Rg8 => new(sizeof(ushort), DdsMasks.Red8, DdsMasks.Green8, 0, 0),
        DdsDxgi.R16 => new(sizeof(ushort), 0xFFFF, 0, 0, 0),
        DdsDxgi.R8 => new(1, DdsMasks.Red8, 0, 0, 0),
        DdsDxgi.A8 => new(1, 0, 0, 0, DdsMasks.Red8),
        DdsDxgi.Bgr565 => new(sizeof(ushort), 0xF800, 0x07E0, 0x001F, 0),
        DdsDxgi.Bgr555A1 => new(sizeof(ushort), 0x7C00, 0x03E0, 0x001F, 0x8000),
        DdsDxgi.Bgra4444 => new(sizeof(ushort), 0x0F00, 0x00F0, 0x000F, 0xF000),
        _ => throw new NotSupportedException("The DDS DXGI pixel format is unsupported."),
    };
}
