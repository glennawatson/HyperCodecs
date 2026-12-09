// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Writes small independent test vectors directly from the DDS header tables.</summary>
internal static class DdsTestFiles
{
    /// <summary>The payload offset without DDS_HEADER_DXT10.</summary>
    internal const int LegacyPayloadOffset = 128;

    /// <summary>The payload offset following DDS_HEADER_DXT10.</summary>
    internal const int ExtendedPayloadOffset = 148;

    /// <summary>The offset of DDS_PIXELFORMAT in a DDS file.</summary>
    private const int PixelFormatOffset = 76;

    /// <summary>The offset of dwCaps.</summary>
    private const int CapabilitiesOffset = 108;

    /// <summary>Builds a legacy mask-based DDS test file.</summary>
    /// <param name="size">The dimensions.</param>
    /// <param name="pitch">The declared row pitch.</param>
    /// <param name="levels">The number of mip levels.</param>
    /// <param name="format">DDS_PIXELFORMAT as 32 hexadecimal bytes.</param>
    /// <param name="payload">The hexadecimal file payload.</param>
    /// <returns>The complete file.</returns>
    internal static byte[] Packed(ImageSize size, uint pitch, uint levels, string format, string payload)
    {
        var pixels = Convert.FromHexString(payload);
        var file = Create(size, levels, LegacyPayloadOffset, pixels);
        Write(file, 0x08, levels > 1 ? 0x2100FU : 0x100FU);
        Write(file, 0x14, pitch);
        Convert.FromHexString(format).CopyTo(file.AsSpan(PixelFormatOffset));
        return file;
    }

    /// <summary>Builds a FourCC DDS test file, with a DX10 header when specified.</summary>
    /// <param name="size">The dimensions.</param>
    /// <param name="fourCharacterCode">The four ASCII format identifier bytes.</param>
    /// <param name="payload">The hexadecimal file payload.</param>
    /// <param name="dxgi">The DXGI identifier if the file should have an extension, otherwise zero.</param>
    /// <param name="alpha">The DX10 alpha convention.</param>
    /// <returns>The complete file.</returns>
    internal static byte[] FourCharacterCode(ImageSize size, ReadOnlySpan<byte> fourCharacterCode, string payload, uint dxgi, uint alpha)
    {
        var pixels = Convert.FromHexString(payload);
        var file = Create(size, 1, dxgi == 0 ? LegacyPayloadOffset : ExtendedPayloadOffset, pixels);
        Write(file, 0x08, 0x1007);
        Write(file, PixelFormatOffset + sizeof(uint), 0x4);
        fourCharacterCode.CopyTo(file.AsSpan(PixelFormatOffset + sizeof(ulong)));
        if (dxgi != 0)
        {
            Write(file, LegacyPayloadOffset, dxgi);
            Write(file, LegacyPayloadOffset + 0x04, 0x3);
            Write(file, LegacyPayloadOffset + 0x0C, 1);
            Write(file, LegacyPayloadOffset + 0x10, alpha);
        }

        return file;
    }

    /// <summary>Creates the header fields common to both forms.</summary>
    /// <param name="size">The top-level dimensions.</param>
    /// <param name="levels">The number of mip levels.</param>
    /// <param name="offset">The file offset of the payload.</param>
    /// <param name="payload">The raw payload bytes.</param>
    /// <returns>The file with the common fields populated.</returns>
    private static byte[] Create(ImageSize size, uint levels, int offset, ReadOnlySpan<byte> payload)
    {
        var file = new byte[offset + payload.Length];
        "DDS "u8.CopyTo(file);
        Write(file, 0x04, 0x7C);
        Write(file, 0x0C, (uint)size.Height);
        Write(file, 0x10, (uint)size.Width);
        Write(file, 0x1C, levels);
        Write(file, PixelFormatOffset, 0x20);
        Write(file, CapabilitiesOffset, levels > 1 ? 0x401008U : 0x1000U);
        payload.CopyTo(file.AsSpan(offset));
        return file;
    }

    /// <summary>Writes one little-endian DDS header field.</summary>
    /// <param name="file">The destination.</param>
    /// <param name="offset">The field offset.</param>
    /// <param name="value">The field value.</param>
    private static void Write(Span<byte> file, int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(file[offset..], value);
}
