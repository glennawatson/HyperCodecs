// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Dds;

/// <summary>Captures the storage metadata for a standalone 2D DDS texture.</summary>
/// <param name="Size">The largest mipmap level dimensions.</param>
/// <param name="LevelCount">The number of mipmap levels.</param>
/// <param name="Storage">The channel layout and compression.</param>
/// <param name="Pitch">The optional declared top-level row pitch.</param>
/// <param name="DataOffset">The file offset of the top-level pixels.</param>
internal readonly record struct DdsHeader(ImageSize Size, int LevelCount, DdsStorage Storage, uint Pitch, int DataOffset)
{
    /// <summary>The required size stored in DDS_HEADER, excluding the signature.</summary>
    internal const int NativeSize = 124;

    /// <summary>The length of the signature and standard header.</summary>
    internal const int BaseLength = sizeof(uint) + NativeSize;

    /// <summary>The size of DDS_HEADER_DXT10.</summary>
    internal const int ExtensionLength = 20;

    /// <summary>The offset of dwFlags.</summary>
    internal const int FlagsOffset = 8;

    /// <summary>The offset of dwHeight.</summary>
    internal const int HeightOffset = 12;

    /// <summary>The offset of dwWidth.</summary>
    internal const int WidthOffset = 16;

    /// <summary>The offset of dwPitchOrLinearSize.</summary>
    internal const int PitchOffset = 20;

    /// <summary>The offset of dwMipMapCount.</summary>
    internal const int LevelsOffset = 28;

    /// <summary>The offset of DDS_PIXELFORMAT.</summary>
    internal const int FormatOffset = 76;

    /// <summary>The offset of dwCaps.</summary>
    internal const int CapabilitiesOffset = 108;

    /// <summary>The required legacy texture flags: caps, dimensions, and pixel format.</summary>
    internal const uint RequiredFlags = 0x1007;

    /// <summary>Indicates uncompressed row pitch.</summary>
    internal const uint PitchFlag = 0x8;

    /// <summary>Indicates compressed top-level byte length.</summary>
    internal const uint LinearSizeFlag = 0x80000;

    /// <summary>Indicates mipmap levels are present.</summary>
    internal const uint LevelsFlag = 0x20000;

    /// <summary>Indicates a single texture surface.</summary>
    internal const uint TextureCapabilities = 0x1000;

    /// <summary>Indicates a complex texture with mipmap levels.</summary>
    internal const uint MipmapCapabilities = 0x400008;

    /// <summary>The D3D10_RESOURCE_DIMENSION value for a two-dimensional texture.</summary>
    internal const uint Texture2D = 3;

    /// <summary>The relative offset of resourceDimension in DDS_HEADER_DXT10.</summary>
    internal const int DimensionOffset = 4;

    /// <summary>The relative offset of arraySize in DDS_HEADER_DXT10.</summary>
    internal const int ArraySizeOffset = 12;

    /// <summary>The relative offset of miscFlags2 in DDS_HEADER_DXT10.</summary>
    internal const int AlphaOffset = 16;

    /// <summary>The offset of dwDepth.</summary>
    private const int DepthOffset = 24;

    /// <summary>The offset of dwCaps2.</summary>
    private const int Capabilities2Offset = 112;

    /// <summary>The cube map, faces and volume bits in dwCaps2.</summary>
    private const uint CubeOrVolume = 0x20FE00;

    /// <summary>The relative offset of miscFlag in DDS_HEADER_DXT10.</summary>
    private const int MiscellaneousOffset = 8;

    /// <summary>Indicates the DX10 texture is a cube map.</summary>
    private const uint TextureCube = 0x4;

    /// <summary>The subset of miscFlags2 that selects the alpha convention.</summary>
    private const uint AlphaModeMask = 0x7;

    /// <summary>Identifies the four-byte DirectDraw Surface signature.</summary>
    /// <param name="source">The start of the file.</param>
    /// <returns>Whether the signature is present.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Matches(ReadOnlySpan<byte> source) => source.StartsWith("DDS "u8);

    /// <summary>Parses and checks the standard header and optional DX10 extension.</summary>
    /// <param name="source">The DDS file bytes.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The validated texture metadata.</returns>
    /// <exception cref="InvalidDataException">The header or mipmap dimensions are invalid.</exception>
    /// <exception cref="NotSupportedException">The texture type is unsupported.</exception>
    internal static DdsHeader Read(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (source.Length < BaseLength || !Matches(source) || ReadField(source, sizeof(uint)) != NativeSize)
        {
            throw new InvalidDataException("The DDS signature or header size is invalid.");
        }

        var size = ReadSize(source);
        if ((ReadField(source, Capabilities2Offset) & CubeOrVolume) != 0 || ReadField(source, DepthOffset) > 1)
        {
            throw new NotSupportedException("DDS cube maps and volume textures are unsupported.");
        }

        var format = source.Slice(FormatOffset, DdsPixelFormat.ByteCount);
        if (DdsPixelFormat.Get(format, 0) != DdsPixelFormat.ByteCount)
        {
            throw new InvalidDataException("The DDS_PIXELFORMAT size is invalid.");
        }

        var levelCount = Math.Max(ReadField(source, LevelsOffset), 1U);
        if (levelCount > MaximumLevels(size))
        {
            throw new InvalidDataException("The DDS mip count exceeds the dimensions.");
        }

        return ReadStorage(source, format, size, (int)levelCount);
    }

    /// <summary>Gets the number of possible levels down to a one-by-one image.</summary>
    /// <param name="size">The top-level dimensions.</param>
    /// <returns>The maximum mipmap count.</returns>
    internal static int MaximumLevels(ImageSize size) => 1 + BitOperations.Log2((uint)Math.Max(size.Width, size.Height));

    /// <summary>Returns the dimensions at a given mipmap level.</summary>
    /// <param name="top">The top-level dimensions.</param>
    /// <param name="level">The zero-based level.</param>
    /// <returns>The requested mipmap dimensions.</returns>
    internal static ImageSize SizeAt(ImageSize top, int level) => new(Math.Max(1, top.Width >> level), Math.Max(1, top.Height >> level));

    /// <summary>Reads a little-endian double word at a fixed header offset.</summary>
    /// <param name="source">The header bytes.</param>
    /// <param name="offset">The offset of the field.</param>
    /// <returns>The unsigned field value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint ReadField(ReadOnlySpan<byte> source, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(source[offset..]);

    /// <summary>Checks the encoded dimensions against the RGBA8 output contract.</summary>
    /// <param name="source">The DDS header bytes.</param>
    /// <returns>Dimensions that fit in a packed RGBA8 span.</returns>
    /// <exception cref="InvalidDataException">The dimensions cannot be represented.</exception>
    private static ImageSize ReadSize(ReadOnlySpan<byte> source)
    {
        var width = ReadField(source, WidthOffset);
        var height = ReadField(source, HeightOffset);
        if (width == 0 || height == 0 || width > int.MaxValue || height > int.MaxValue)
        {
            throw new InvalidDataException("The DDS dimensions are invalid.");
        }

        ImageSize size = new((int)width, (int)height);
        _ = size.RedGreenBlueAlphaByteCount;
        return size;
    }

    /// <summary>Reads the DDS_PIXELFORMAT selection and any DX10 header.</summary>
    /// <param name="source">The DDS file bytes.</param>
    /// <param name="format">The standard pixel format block.</param>
    /// <param name="size">The top-level dimensions.</param>
    /// <param name="levelCount">The checked number of levels.</param>
    /// <returns>The storage and payload offset.</returns>
    private static DdsHeader ReadStorage(ReadOnlySpan<byte> source, ReadOnlySpan<byte> format, ImageSize size, int levelCount)
    {
        var flags = DdsPixelFormat.Get(format, DdsPixelFormat.FlagsField);
        var headerFlags = ReadField(source, FlagsOffset);
        var pitch = (headerFlags & PitchFlag) != 0 ? ReadField(source, PitchOffset) : 0;
        if ((flags & DdsPixelFormat.FourCharacterCode) == 0)
        {
            var masks = DdsPixelFormat.ReadMasks(format, flags);
            return new(size, levelCount, new(DdsBlockFormat.None, masks, DdsAlphaMode.Unknown), pitch, BaseLength);
        }

        var code = DdsPixelFormat.Get(format, DdsPixelFormat.FourCharacterCodeField);
        return code == DdsStorage.Dx10
            ? new(size, levelCount, ReadDx10(source[BaseLength..]), pitch, BaseLength + ExtensionLength)
            : new(size, levelCount, DdsStorage.FromFourCharacterCode(code), 0, BaseLength);
    }

    /// <summary>Reads DDS_HEADER_DXT10, limiting playback to a single non-cube 2D texture.</summary>
    /// <param name="extension">The bytes after the standard header.</param>
    /// <returns>The selected DXGI storage.</returns>
    /// <exception cref="InvalidDataException">The extension is truncated or its array size is zero.</exception>
    /// <exception cref="NotSupportedException">The DX10 resource type or alpha convention is unsupported.</exception>
    private static DdsStorage ReadDx10(ReadOnlySpan<byte> extension)
    {
        if (extension.Length < ExtensionLength || ReadField(extension, ArraySizeOffset) == 0)
        {
            throw new InvalidDataException("The DDS DX10 extension is truncated or has an empty array.");
        }

        if (ReadField(extension, DimensionOffset) != Texture2D || ReadField(extension, ArraySizeOffset) != 1 || (ReadField(extension, MiscellaneousOffset) & TextureCube) != 0)
        {
            throw new NotSupportedException("Only a single DDS DX10 two-dimensional texture is supported.");
        }

        var alpha = (DdsAlphaMode)(ReadField(extension, AlphaOffset) & AlphaModeMask);
        if (alpha >= DdsAlphaMode.Custom)
        {
            throw new NotSupportedException("The DDS DX10 alpha convention is unsupported.");
        }

        return DdsStorage.FromDxgi((DdsDxgi)ReadField(extension, 0), alpha);
    }
}
