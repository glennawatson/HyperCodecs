// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Dds;

namespace HyperCodecs.Images.Ktx;

/// <summary>The stored size and interpretation of one physical texel or block.</summary>
/// <param name="Channels">The component order of unpacked samples.</param>
/// <param name="ComponentBytes">The byte width of each unpacked component.</param>
/// <param name="TexelBytes">The byte width of one texel or compressed block.</param>
/// <param name="TypeBytes">The type size specified by the container.</param>
/// <param name="PackedFields">RGBA bit fields, with shift in the high nibble and width in the low nibble of each byte.</param>
/// <param name="BlockFormat">The compression type, or null for uncompressed pixels.</param>
internal readonly record struct KtxPixelFormat(
    KtxChannels Channels,
    int ComponentBytes,
    int TexelBytes,
    int TypeBytes,
    uint PackedFields,
    DdsBlockFormat? BlockFormat)
{
    /// <summary>Gets the edge length of supported compressed blocks.</summary>
    internal const int BlockEdge = 4;

    /// <summary>The size in bytes of one RGB8 texel.</summary>
    private const int RedGreenBlueBytes = 3;

    /// <summary>Gets whether file rows are already stored as packed RGBA8.</summary>
    internal bool IsRedGreenBlueAlpha8 => Channels == KtxChannels.RedGreenBlueAlpha && ComponentBytes == 1;

    /// <summary>Gets the KTX 2 alignment of uncompressed mipmap payloads.</summary>
    internal int MipmapAlignment => TexelBytes % RedGreenBlueBytes == 0 ? RedGreenBlueBytes * sizeof(uint) : Math.Max(sizeof(uint), TexelBytes);

    /// <summary>Creates an unpacked unsigned component layout.</summary>
    /// <param name="channels">The component order.</param>
    /// <param name="componentBytes">The byte width of each component.</param>
    /// <returns>The texel layout.</returns>
    internal static KtxPixelFormat Unpacked(KtxChannels channels, int componentBytes)
    {
        const int RedGreenBlueComponents = 3;
        var count = channels switch
        {
            KtxChannels.RedGreen or KtxChannels.LuminanceAlpha => sizeof(ushort),
            KtxChannels.RedGreenBlue or KtxChannels.BlueGreenRed => RedGreenBlueComponents,
            KtxChannels.RedGreenBlueAlpha or KtxChannels.BlueGreenRedAlpha => ImageSize.PixelBytes,
            _ => 1,
        };
        return new(channels, componentBytes, count * componentBytes, componentBytes, 0, null);
    }

    /// <summary>Creates a packed 16-bit UNORM layout.</summary>
    /// <param name="fields">The channel shifts and widths.</param>
    /// <returns>The texel layout.</returns>
    internal static KtxPixelFormat Packed(uint fields) =>
        new(KtxChannels.RedGreenBlueAlpha, 0, sizeof(ushort), sizeof(ushort), fields, null);

    /// <summary>Creates a 4-by-4 block-compressed layout.</summary>
    /// <param name="format">The stored block format.</param>
    /// <returns>The block layout.</returns>
    internal static KtxPixelFormat Compressed(DdsBlockFormat format) =>
        new(KtxChannels.RedGreenBlueAlpha, 0, DdsBlockDecoder.GetBlockLength(format), 1, 0, format);

    /// <summary>Gets the number of bytes in a row of texels or blocks.</summary>
    /// <param name="width">The image width in texels.</param>
    /// <param name="legacy">Whether KTX 1's OpenGL unpack alignment applies.</param>
    /// <returns>The row stride.</returns>
    internal int RowStride(int width, bool legacy)
    {
        var bytes = KtxBounds.Multiply(Units(width), TexelBytes);
        return legacy ? KtxBounds.Align(bytes, sizeof(uint)) : bytes;
    }

    /// <summary>Gets the number of texels or blocks along an axis.</summary>
    /// <param name="texels">The size of the axis in texels.</param>
    /// <returns>The physical size on the axis.</returns>
    internal int Units(int texels) => BlockFormat is null ? texels : ((texels - 1) / BlockEdge) + 1;
}
