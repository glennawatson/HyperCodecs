// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Images.Dds;

namespace HyperCodecs.Images.Ktx;

/// <summary>Resolves the Vulkan texel formats in KTX 2 section 3.2 and Appendix B.</summary>
internal static class KtxVulkanFormats
{
    /// <summary>The Vulkan format for eight-bit sRGB colour and linear alpha.</summary>
    internal const uint RedGreenBlueAlpha8Srgb = 43;

    /// <summary>The Vulkan BC7 sRGB block format.</summary>
    internal const uint Bc7Srgb = 146;

    /// <summary>The first Vulkan format with eight-bit components.</summary>
    private const uint First8Bit = 9;

    /// <summary>The first Vulkan format with sixteen-bit components.</summary>
    private const uint First16Bit = 70;

    /// <summary>The specified first block for this layout.</summary>
    private const uint FirstBlock = 131;

    /// <summary>The size of a consecutive group of Vulkan numeric encodings.</summary>
    private const uint NumericEncodings = 7;

    /// <summary>Resolves a Vulkan format to its physical pixel layout.</summary>
    /// <param name="format">The Vulkan format identifier.</param>
    /// <returns>The stored layout.</returns>
    internal static KtxPixelFormat Resolve(uint format) => format switch
    {
        < First8Bit => ResolvePacked(format),
        < First16Bit => Resolve8Bit(format - First8Bit),
        < FirstBlock => Resolve16Bit(format - First16Bit),
        _ => KtxPixelFormat.Compressed(ResolveBlocks(format)),
    };

    /// <summary>Resolves Vulkan's packed unsigned normalized 16-bit formats.</summary>
    /// <param name="format">The Vulkan format identifier.</param>
    /// <returns>The physical pixel layout.</returns>
    /// <exception cref="NotSupportedException">The packed format is not defined or supported.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static KtxPixelFormat ResolvePacked(uint format) => KtxPixelFormat.Packed(format switch
    {
        0x02 => 0x044484C4,
        0x03 => 0x04C48444,
        0x04 => 0x000556B5,
        0x05 => 0x00B55605,
        0x06 => 0x011565B5,
        0x07 => 0x01B56515,
        0x08 => 0xF10555A5,
        _ => throw new NotSupportedException("Unsupported packed or undefined KTX 2 Vulkan format."),
    });

    /// <summary>Resolves Vulkan's eight-bit UNORM and sRGB formats.</summary>
    /// <param name="index">The offset from VK_FORMAT_R8_UNORM.</param>
    /// <returns>The stored layout.</returns>
    /// <exception cref="NotSupportedException">The format is not an eight-bit UNORM or sRGB layout.</exception>
    private static KtxPixelFormat Resolve8Bit(uint index)
    {
        const uint AlphaBlueGreenRedGroup = 6;
        var order = index / NumericEncodings;
        if (order > AlphaBlueGreenRedGroup || (index % NumericEncodings is not 0 and not NumericEncodings - 1))
        {
            throw new NotSupportedException("Unsupported eight-bit KTX 2 Vulkan format.");
        }

        // A8B8G8R8_PACK32 is physically RGBA in a little-endian file.
        return order == AlphaBlueGreenRedGroup
            ? KtxPixelFormat.Unpacked(KtxChannels.RedGreenBlueAlpha, 1) with { TypeBytes = sizeof(uint) }
            : KtxPixelFormat.Unpacked((KtxChannels)(order + 1), 1);
    }

    /// <summary>Resolves Vulkan's unpacked 16-bit UNORM formats.</summary>
    /// <param name="index">The offset from VK_FORMAT_R16_UNORM.</param>
    /// <returns>The stored layout.</returns>
    /// <exception cref="NotSupportedException">The format is not a supported sixteen-bit UNORM layout.</exception>
    private static KtxPixelFormat Resolve16Bit(uint index)
    {
        if (index % NumericEncodings != 0)
        {
            throw new NotSupportedException("Unsupported 16-bit KTX 2 Vulkan format.");
        }

        var channels = (index / NumericEncodings) switch
        {
            0 => KtxChannels.Red,
            1 => KtxChannels.RedGreen,
            0x02 => KtxChannels.RedGreenBlue,
            0x03 => KtxChannels.RedGreenBlueAlpha,
            _ => throw new NotSupportedException("Unsupported 16-bit KTX 2 Vulkan format."),
        };
        return KtxPixelFormat.Unpacked(channels, sizeof(ushort));
    }

    /// <summary>Maps supported Vulkan block-compressed formats.</summary>
    /// <param name="format">The Vulkan format identifier.</param>
    /// <returns>The BC encoding.</returns>
    /// <exception cref="NotSupportedException">The compressed format is not a supported BC encoding.</exception>
    private static DdsBlockFormat ResolveBlocks(uint format) => format switch
    {
        0x83 or 0x84 => DdsBlockFormat.Bc1RedGreenBlue,
        0x85 or 0x86 => DdsBlockFormat.Bc1,
        0x87 or 0x88 => DdsBlockFormat.Bc2,
        0x89 or 0x8A => DdsBlockFormat.Bc3,
        0x8B => DdsBlockFormat.Bc4Unsigned,
        0x8C => DdsBlockFormat.Bc4Signed,
        0x8D => DdsBlockFormat.Bc5Unsigned,
        0x8E => DdsBlockFormat.Bc5Signed,
        0x91 or Bc7Srgb => DdsBlockFormat.Bc7,
        _ => throw new NotSupportedException("Unsupported KTX 2 compressed Vulkan format."),
    };
}
