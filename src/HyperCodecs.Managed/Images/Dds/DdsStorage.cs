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
    /// <summary>The little-endian four-character code for a DDS_HEADER_DXT10.</summary>
    internal const uint Dx10 = 0x30315844;

    /// <summary>The DXT1 four-character code.</summary>
    private const uint Dxt1 = 0x31545844;

    /// <summary>The DXT2 four-character code.</summary>
    private const uint Dxt2 = 0x32545844;

    /// <summary>The DXT3 four-character code.</summary>
    private const uint Dxt3 = 0x33545844;

    /// <summary>The DXT4 four-character code.</summary>
    private const uint Dxt4 = 0x34545844;

    /// <summary>The DXT5 four-character code.</summary>
    private const uint Dxt5 = 0x35545844;

    /// <summary>The ATI1 four-character code.</summary>
    private const uint Ati1 = 0x31495441;

    /// <summary>The ATI2 four-character code.</summary>
    private const uint Ati2 = 0x32495441;

    /// <summary>The BC4U four-character code.</summary>
    private const uint Bc4U = 0x55344342;

    /// <summary>The BC4S four-character code.</summary>
    private const uint Bc4S = 0x53344342;

    /// <summary>The BC5U four-character code.</summary>
    private const uint Bc5U = 0x55354342;

    /// <summary>The BC5S four-character code.</summary>
    private const uint Bc5S = 0x53354342;

    /// <summary>The legacy four-character codes and the storage each selects.</summary>
    private static readonly (uint Code, DdsBlockFormat Block, DdsAlphaMode Alpha)[] FourCharacterCodes =
    [
        (Dxt1, DdsBlockFormat.Bc1, DdsAlphaMode.Straight),
        (Dxt2, DdsBlockFormat.Bc2, DdsAlphaMode.Premultiplied),
        (Dxt3, DdsBlockFormat.Bc2, DdsAlphaMode.Straight),
        (Dxt4, DdsBlockFormat.Bc3, DdsAlphaMode.Premultiplied),
        (Dxt5, DdsBlockFormat.Bc3, DdsAlphaMode.Straight),
        (Ati1, DdsBlockFormat.Bc4Unsigned, DdsAlphaMode.Opaque),
        (Bc4U, DdsBlockFormat.Bc4Unsigned, DdsAlphaMode.Opaque),
        (Bc4S, DdsBlockFormat.Bc4Signed, DdsAlphaMode.Opaque),
        (Ati2, DdsBlockFormat.Bc5Unsigned, DdsAlphaMode.Opaque),
        (Bc5U, DdsBlockFormat.Bc5Unsigned, DdsAlphaMode.Opaque),
        (Bc5S, DdsBlockFormat.Bc5Signed, DdsAlphaMode.Opaque),
    ];

    /// <summary>The block-compressed DXGI formats and their block layouts.</summary>
    private static readonly (DdsDxgi Format, DdsBlockFormat Block)[] DxgiBlocks =
    [
        (DdsDxgi.Bc1, DdsBlockFormat.Bc1),
        (DdsDxgi.Bc1Srgb, DdsBlockFormat.Bc1),
        (DdsDxgi.Bc2, DdsBlockFormat.Bc2),
        (DdsDxgi.Bc2Srgb, DdsBlockFormat.Bc2),
        (DdsDxgi.Bc3, DdsBlockFormat.Bc3),
        (DdsDxgi.Bc3Srgb, DdsBlockFormat.Bc3),
        (DdsDxgi.Bc4Unsigned, DdsBlockFormat.Bc4Unsigned),
        (DdsDxgi.Bc4Signed, DdsBlockFormat.Bc4Signed),
        (DdsDxgi.Bc5Unsigned, DdsBlockFormat.Bc5Unsigned),
        (DdsDxgi.Bc5Signed, DdsBlockFormat.Bc5Signed),
        (DdsDxgi.Bc7, DdsBlockFormat.Bc7),
        (DdsDxgi.Bc7Srgb, DdsBlockFormat.Bc7),
    ];

    /// <summary>The typed UNORM DXGI formats and their packed channel masks.</summary>
    private static readonly (DdsDxgi Format, DdsMasks Masks)[] DxgiMasks =
    [
        (DdsDxgi.RedGreenBlueAlpha8, DdsMasks.RedGreenBlueAlpha8),
        (DdsDxgi.RedGreenBlueAlpha8Srgb, DdsMasks.RedGreenBlueAlpha8),
        (DdsDxgi.BlueGreenRedAlpha8, DdsMasks.BlueGreenRedAlpha8),
        (DdsDxgi.BlueGreenRedAlpha8Srgb, DdsMasks.BlueGreenRedAlpha8),
        (DdsDxgi.BlueGreenRedUnused8, DdsMasks.BlueGreenRedUnused8),
        (DdsDxgi.BlueGreenRedUnused8Srgb, DdsMasks.BlueGreenRedUnused8),
        (DdsDxgi.RedGreenBlueAlpha16, new(sizeof(ulong), 0x000000000000FFFF, 0x00000000FFFF0000, 0x0000FFFF00000000, 0xFFFF000000000000)),
        (DdsDxgi.RedGreenBlue10A2, new(sizeof(uint), 0x000003FF, 0x000FFC00, 0x3FF00000, 0xC0000000)),
        (DdsDxgi.RedGreen16, new(sizeof(uint), 0x0000FFFF, 0xFFFF0000, 0, 0)),
        (DdsDxgi.RedGreen8, new(sizeof(ushort), DdsMasks.Red8, DdsMasks.Green8, 0, 0)),
        (DdsDxgi.R16, new(sizeof(ushort), 0xFFFF, 0, 0, 0)),
        (DdsDxgi.R8, new(1, DdsMasks.Red8, 0, 0, 0)),
        (DdsDxgi.A8, new(1, 0, 0, 0, DdsMasks.Red8)),
        (DdsDxgi.BlueGreenRed565, new(sizeof(ushort), 0xF800, 0x07E0, 0x001F, 0)),
        (DdsDxgi.BlueGreenRed555A1, new(sizeof(ushort), 0x7C00, 0x03E0, 0x001F, 0x8000)),
        (DdsDxgi.BlueGreenRedAlpha4444, new(sizeof(ushort), 0x0F00, 0x00F0, 0x000F, 0xF000)),
    ];

    /// <summary>Gets whether the payload uses independently compressed blocks.</summary>
    internal bool IsCompressed => Block != DdsBlockFormat.None;

    /// <summary>Creates a storage description from an explicit legacy four-character code.</summary>
    /// <param name="code">The little-endian four-character code.</param>
    /// <returns>The compression and alpha conventions.</returns>
    /// <exception cref="NotSupportedException">The four-character code is unsupported or ambiguous.</exception>
    internal static DdsStorage FromFourCharacterCode(uint code)
    {
        foreach (var entry in FourCharacterCodes)
        {
            if (entry.Code == code)
            {
                return new(entry.Block, default, entry.Alpha);
            }
        }

        throw new NotSupportedException("The DDS FourCC is unsupported.");
    }

    /// <summary>Creates the block or channel layout indicated by the DXGI format.</summary>
    /// <param name="format">The format from DDS_HEADER_DXT10.</param>
    /// <param name="alpha">The alpha convention from DDS_HEADER_DXT10.</param>
    /// <returns>The complete storage description.</returns>
    /// <exception cref="NotSupportedException">The DXGI format is unsupported.</exception>
    internal static DdsStorage FromDxgi(DdsDxgi format, DdsAlphaMode alpha)
    {
        foreach (var entry in DxgiBlocks)
        {
            if (entry.Format != format)
            {
                continue;
            }

            var opaqueColor = entry.Block == DdsBlockFormat.Bc1 && alpha == DdsAlphaMode.Opaque;
            return new(opaqueColor ? DdsBlockFormat.Bc1RedGreenBlue : entry.Block, default, alpha);
        }

        foreach (var entry in DxgiMasks)
        {
            if (entry.Format == format)
            {
                return new(DdsBlockFormat.None, entry.Masks, alpha);
            }
        }

        throw new NotSupportedException("The DDS DXGI pixel format is unsupported.");
    }
}
