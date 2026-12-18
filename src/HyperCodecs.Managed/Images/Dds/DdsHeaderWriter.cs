// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Dds;

/// <summary>Writes DDS_HEADER, DDS_PIXELFORMAT, and optional DDS_HEADER_DXT10.</summary>
internal static class DdsHeaderWriter
{
    /// <summary>Writes the header for a single two-dimensional texture.</summary>
    /// <param name="destination">The encoded file destination.</param>
    /// <param name="size">The largest level's dimensions.</param>
    /// <param name="levels">The number of stored levels.</param>
    /// <param name="format">The wire format identifiers.</param>
    internal static void Write(IBufferWriter<byte> destination, ImageSize size, int levels, in DdsWriteFormat format)
    {
        var extended = format.FourCharacterCode == DdsStorage.Dx10;
        var length = DdsHeader.BaseLength + (extended ? DdsHeader.ExtensionLength : 0);
        var header = destination.GetSpan(length)[..length];
        header.Clear();
        "DDS "u8.CopyTo(header);
        WriteField(header, sizeof(uint), DdsHeader.NativeSize);
        WriteField(header, DdsHeader.HeightOffset, (uint)size.Height);
        WriteField(header, DdsHeader.WidthOffset, (uint)size.Width);
        WriteLayout(header, size, levels, format.Storage);
        WritePixelFormat(header[DdsHeader.FormatOffset..], format);
        if (extended)
        {
            var extension = header[DdsHeader.BaseLength..];
            WriteField(extension, 0, (uint)format.Dxgi);
            WriteField(extension, DdsHeader.DimensionOffset, DdsHeader.Texture2D);
            WriteField(extension, DdsHeader.ArraySizeOffset, 1);
            WriteField(extension, DdsHeader.AlphaOffset, (uint)format.Storage.Alpha);
        }

        destination.Advance(length);
    }

    /// <summary>Writes the pitch or top-level linear size and texture caps.</summary>
    /// <param name="header">The DDS header.</param>
    /// <param name="size">The largest level's dimensions.</param>
    /// <param name="levels">The number of levels.</param>
    /// <param name="storage">The pixel or block layout.</param>
    private static void WriteLayout(Span<byte> header, ImageSize size, int levels, in DdsStorage storage)
    {
        var flags = DdsHeader.RequiredFlags | (storage.IsCompressed ? DdsHeader.LinearSizeFlag : DdsHeader.PitchFlag);
        var capabilities = DdsHeader.TextureCapabilities;
        if (levels > 1)
        {
            flags |= DdsHeader.LevelsFlag;
            capabilities |= DdsHeader.MipmapCapabilities;
            WriteField(header, DdsHeader.LevelsOffset, (uint)levels);
        }

        var pitch = DdsMipmapLayout.TightPitch(size.Width, storage);
        WriteField(header, DdsHeader.FlagsOffset, flags);
        WriteField(header, DdsHeader.CapabilitiesOffset, capabilities);
        WriteField(header, DdsHeader.PitchOffset, (uint)(storage.IsCompressed ? pitch * DdsMipmapLayout.RowCount(size.Height, storage) : pitch));
    }

    /// <summary>Writes the legacy DDS_PIXELFORMAT fields.</summary>
    /// <param name="header">The bytes beginning at DDS_PIXELFORMAT.</param>
    /// <param name="format">The format identifier and masks.</param>
    private static void WritePixelFormat(Span<byte> header, in DdsWriteFormat format)
    {
        WriteField(header, 0, DdsPixelFormat.ByteCount);
        if (format.FourCharacterCode != 0)
        {
            WriteField(header, DdsPixelFormat.FlagsField * sizeof(uint), DdsPixelFormat.FourCharacterCode);
            WriteField(header, DdsPixelFormat.FourCharacterCodeField * sizeof(uint), format.FourCharacterCode);
            return;
        }

        var masks = format.Storage.Masks;
        WriteField(header, DdsPixelFormat.FlagsField * sizeof(uint), DdsPixelFormat.RedGreenBlue | DdsPixelFormat.AlphaPixels);
        WriteField(header, DdsPixelFormat.BitsField * sizeof(uint), (uint)(masks.Bytes * DdsBlockColor.ByteBits));
        WriteField(header, DdsPixelFormat.RedField * sizeof(uint), (uint)masks.Red);
        WriteField(header, DdsPixelFormat.GreenField * sizeof(uint), (uint)masks.Green);
        WriteField(header, DdsPixelFormat.BlueField * sizeof(uint), (uint)masks.Blue);
        WriteField(header, DdsPixelFormat.AlphaField * sizeof(uint), (uint)masks.Alpha);
    }

    /// <summary>Writes one little-endian double word.</summary>
    /// <param name="destination">The header bytes.</param>
    /// <param name="offset">The field offset.</param>
    /// <param name="value">The unsigned value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteField(Span<byte> destination, int offset, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(destination[offset..], value);
}
