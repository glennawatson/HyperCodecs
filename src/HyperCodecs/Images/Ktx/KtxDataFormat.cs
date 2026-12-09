// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Ktx;

/// <summary>Reads and writes the basic descriptor specified by KTX 2 section 3.10.</summary>
internal static class KtxDataFormat
{
    /// <summary>The complete descriptor length for four unsigned sRGB/alpha samples.</summary>
    internal const int RedGreenBlueAlphaDescriptorLength = sizeof(uint) + RedGreenBlueAlphaBasicLength;

    /// <summary>The complete descriptor length of the single BC7 texel block sample.</summary>
    internal const int Bc7DescriptorLength = sizeof(uint) + BasicHeaderLength + SampleLength;

    /// <summary>The descriptor header size in bytes.</summary>
    private const int DescriptorHeaderLength = 8;

    /// <summary>The basic header size in bytes.</summary>
    private const int BasicHeaderLength = 24;

    /// <summary>The byte offset of the version field.</summary>
    private const int VersionOffset = 4;

    /// <summary>The byte offset of the block size field.</summary>
    private const int BlockSizeOffset = 6;

    /// <summary>The byte offset of the color model field.</summary>
    private const int ColorModelOffset = 8;

    /// <summary>The byte offset of the primaries field.</summary>
    private const int PrimariesOffset = 9;

    /// <summary>The byte offset of the transfer field.</summary>
    private const int TransferOffset = 10;

    /// <summary>The byte offset of the flags field.</summary>
    private const int FlagsOffset = 11;

    /// <summary>The byte offset of the dimensions field.</summary>
    private const int DimensionsOffset = 12;

    /// <summary>The byte offset of the first plane field.</summary>
    private const int FirstPlaneOffset = 16;

    /// <summary>The sample size in bytes.</summary>
    private const int SampleLength = 16;

    /// <summary>The byte offset of the sample bit length field.</summary>
    private const int SampleBitLengthOffset = 2;

    /// <summary>The byte offset of the channel field.</summary>
    private const int ChannelOffset = 3;

    /// <summary>The byte offset of the sample upper field.</summary>
    private const int SampleUpperOffset = 12;

    /// <summary>The specified bits per byte for this layout.</summary>
    private const int BitsPerByte = 8;

    /// <summary>The supported format version.</summary>
    private const int Version = 2;

    /// <summary>The Khronos RGB data model identifier.</summary>
    private const byte RedGreenBlueStencilDepthAlpha = 1;

    /// <summary>The Khronos BC7 data model identifier.</summary>
    private const byte Bc7 = 134;

    /// <summary>The Khronos BT.709 primaries identifier.</summary>
    private const byte Bt709 = 1;

    /// <summary>The data format descriptor value for the linear transfer function.</summary>
    private const byte Linear = 1;

    /// <summary>The data format descriptor value for the srgb transfer function.</summary>
    private const byte Srgb = 2;

    /// <summary>The specified alpha premultiplied for this layout.</summary>
    private const byte AlphaPremultiplied = 1;

    /// <summary>The specified alpha channel for this layout.</summary>
    private const byte AlphaChannel = 0x0F;

    /// <summary>The specified linear qualifier for this layout.</summary>
    private const byte LinearQualifier = 0x10;

    /// <summary>The rgba basic size in bytes.</summary>
    private const int RedGreenBlueAlphaBasicLength = BasicHeaderLength + (ImageSize.PixelBytes * SampleLength);

    /// <summary>Validates the descriptor extent and reads the basic descriptor's alpha flag.</summary>
    /// <param name="source">The descriptor section, including its total length.</param>
    /// <param name="format">The known texel layout.</param>
    /// <param name="scheme">The KTX supercompression scheme.</param>
    /// <param name="token">Cancels descriptor parsing.</param>
    /// <returns>The association between the samples and their opacity.</returns>
    /// <exception cref="InvalidDataException">The descriptor's total length or block layout is invalid.</exception>
    internal static KtxAlphaMode Read(ReadOnlySpan<byte> source, KtxPixelFormat format, KtxSupercompression scheme, CancellationToken token)
    {
        var totalLength = BinaryPrimitives.ReadUInt32LittleEndian(KtxBounds.Slice(source, 0, sizeof(uint)));
        if (totalLength != (uint)source.Length)
        {
            throw new InvalidDataException("KTX 2 descriptor length does not match its index.");
        }

        var blocks = source[sizeof(uint)..];
        var basic = ReadBlock(blocks);
        ValidateBasic(basic, format, scheme);
        blocks = blocks[basic.Length..];
        while (!blocks.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            blocks = blocks[ReadBlock(blocks).Length..];
        }

        return ReadAlphaMode(basic);
    }

    /// <summary>Writes the Khronos basic descriptor for VK_FORMAT_R8G8B8A8_SRGB.</summary>
    /// <param name="destination">The zero-initialized descriptor span.</param>
    internal static void Write(Span<byte> destination)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(destination, RedGreenBlueAlphaDescriptorLength);
        var block = destination[sizeof(uint)..];
        BinaryPrimitives.WriteUInt16LittleEndian(block[VersionOffset..], Version);
        BinaryPrimitives.WriteUInt16LittleEndian(block[BlockSizeOffset..], RedGreenBlueAlphaBasicLength);
        block[ColorModelOffset] = RedGreenBlueStencilDepthAlpha;
        block[PrimariesOffset] = Bt709;
        block[TransferOffset] = Srgb;
        block[FirstPlaneOffset] = ImageSize.PixelBytes;
        var samples = block[BasicHeaderLength..];
        for (var channel = 0; channel < ImageSize.PixelBytes; channel++)
        {
            var sample = samples[(channel * SampleLength)..];
            BinaryPrimitives.WriteUInt16LittleEndian(sample, (ushort)(channel * BitsPerByte));
            sample[SampleBitLengthOffset] = BitsPerByte - 1;
            sample[ChannelOffset] = channel == ImageSize.PixelBytes - 1 ? (byte)(AlphaChannel | LinearQualifier) : (byte)channel;
            BinaryPrimitives.WriteUInt32LittleEndian(sample[SampleUpperOffset..], byte.MaxValue);
        }
    }

    /// <summary>Writes the BC7 sRGB variant of the Khronos Data Format specification table 50 descriptor.</summary>
    /// <param name="destination">The zero-initialized descriptor span.</param>
    internal static void WriteBc7(Span<byte> destination)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(destination, Bc7DescriptorLength);
        var block = destination[sizeof(uint)..];
        BinaryPrimitives.WriteUInt16LittleEndian(block[VersionOffset..], Version);
        BinaryPrimitives.WriteUInt16LittleEndian(block[BlockSizeOffset..], Bc7DescriptorLength - sizeof(uint));
        block[ColorModelOffset] = Bc7;
        block[PrimariesOffset] = Bt709;
        block[TransferOffset] = Srgb;
        block[DimensionsOffset] = KtxPixelFormat.BlockEdge - 1;
        block[DimensionsOffset + 1] = KtxPixelFormat.BlockEdge - 1;
        block[FirstPlaneOffset] = KtxImagePayload.BlockBytes;
        var sample = block[BasicHeaderLength..];
        sample[SampleBitLengthOffset] = (KtxImagePayload.BlockBytes * BitsPerByte) - 1;
        BinaryPrimitives.WriteUInt32LittleEndian(sample[SampleUpperOffset..], uint.MaxValue);
    }

    /// <summary>Returns the first descriptor block and validates its size and alignment.</summary>
    /// <param name="source">The unparsed descriptor blocks.</param>
    /// <returns>The bounded first descriptor block.</returns>
    /// <exception cref="InvalidDataException">The descriptor block is truncated or its size is not aligned.</exception>
    private static ReadOnlySpan<byte> ReadBlock(ReadOnlySpan<byte> source)
    {
        var prefix = KtxBounds.Slice(source, 0, DescriptorHeaderLength);
        var length = BinaryPrimitives.ReadUInt16LittleEndian(prefix[BlockSizeOffset..]);
        if (length < DescriptorHeaderLength || length % sizeof(uint) != 0)
        {
            throw new InvalidDataException("Invalid KTX 2 descriptor block size.");
        }

        return KtxBounds.Slice(source, 0, length);
    }

    /// <summary>Determines the transfer function needed to restore straight color.</summary>
    /// <param name="basic">The basic data format descriptor block.</param>
    /// <returns>The alpha and transfer interpretation.</returns>
    /// <exception cref="NotSupportedException">The premultiplied samples use an unsupported transfer function.</exception>
    private static KtxAlphaMode ReadAlphaMode(ReadOnlySpan<byte> basic) => (basic[FlagsOffset] & AlphaPremultiplied) == 0
        ? KtxAlphaMode.Straight
        : basic[TransferOffset] switch
        {
            0 or Linear => KtxAlphaMode.Linear,
            Srgb => KtxAlphaMode.Srgb,
            _ => throw new NotSupportedException("Unsupported transfer function for premultiplied KTX 2 samples."),
        };

    /// <summary>Checks the basic descriptor against the supported Vulkan texel layout.</summary>
    /// <param name="block">The basic descriptor block.</param>
    /// <param name="format">The known texel layout.</param>
    /// <param name="scheme">The compression scheme.</param>
    /// <exception cref="InvalidDataException">The descriptor structure or texel layout is invalid.</exception>
    private static void ValidateBasic(ReadOnlySpan<byte> block, KtxPixelFormat format, KtxSupercompression scheme)
    {
        if (block.Length < BasicHeaderLength || (block.Length - BasicHeaderLength) % SampleLength != 0
            || BinaryPrimitives.ReadUInt32LittleEndian(block) != 0)
        {
            throw new InvalidDataException("KTX 2 requires a basic Khronos data format descriptor.");
        }

        ValidateDimensions(block, format.BlockFormat is null ? 0 : KtxPixelFormat.BlockEdge - 1);
        var planeBytes = block[FirstPlaneOffset];

        // Early KTX 2 revisions permitted all-zero plane sizes for supercompressed data.
        if (planeBytes != format.TexelBytes && (scheme == KtxSupercompression.None || planeBytes != 0))
        {
            throw new InvalidDataException("KTX 2 descriptor plane size does not match the pixel format.");
        }
    }

    /// <summary>Checks the descriptor's texel block dimensions.</summary>
    /// <param name="block">The basic descriptor block.</param>
    /// <param name="axis">The width and height minus one.</param>
    /// <exception cref="InvalidDataException">The descriptor block dimensions do not match the pixel format.</exception>
    private static void ValidateDimensions(ReadOnlySpan<byte> block, int axis)
    {
        if (block[DimensionsOffset] != axis || block[DimensionsOffset + 1] != axis
            || block[(DimensionsOffset + sizeof(ushort))..FirstPlaneOffset].ContainsAnyExcept((byte)0))
        {
            throw new InvalidDataException("The KTX 2 descriptor block dimensions do not match the pixel format.");
        }
    }
}
