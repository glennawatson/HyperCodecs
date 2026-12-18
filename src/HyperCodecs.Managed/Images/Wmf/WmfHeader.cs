// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Wmf;

/// <summary>The declared WMF record range, object capacity and optional physical frame.</summary>
/// <param name="RecordOffset">The offset of the first drawing or state record.</param>
/// <param name="End">The exclusive end of the standard metafile.</param>
/// <param name="ObjectCount">The declared capacity of the object table.</param>
/// <param name="Frame">The placeable header frame, if present.</param>
/// <param name="UnitsPerInch">The logical units per inch, or zero for a standard metafile.</param>
internal readonly record struct WmfHeader(int RecordOffset, int End, int ObjectCount, WmfBounds Frame, int UnitsPerInch)
{
    /// <summary>The combined size of the placeable and standard headers.</summary>
    internal const int CombinedBytes = PlaceableBytes + HeaderBytes;

    /// <summary>The Aldus placeable header signature.</summary>
    private const uint PlaceableSignature = 0x9AC6CDD7;

    /// <summary>The standard header length in 16-bit words.</summary>
    private const int HeaderWords = 9;

    /// <summary>The standard header length in bytes.</summary>
    private const int HeaderBytes = HeaderWords * sizeof(ushort);

    /// <summary>The placeable header length in bytes.</summary>
    private const int PlaceableBytes = 22;

    /// <summary>The minimum standard header and EOF length in words.</summary>
    private const int MinimumWords = HeaderWords + WmfRecords.RecordHeaderWords;

    /// <summary>The checksum field offset in the placeable header.</summary>
    private const int ChecksumOffset = PlaceableBytes - sizeof(ushort);

    /// <summary>The frame coordinates offset in the placeable header.</summary>
    private const int FrameOffset = sizeof(uint) + sizeof(ushort);

    /// <summary>The right edge in the placeable frame.</summary>
    private const int RightOffset = FrameOffset + sizeof(uint);

    /// <summary>The bottom edge in the placeable frame.</summary>
    private const int BottomOffset = RightOffset + sizeof(short);

    /// <summary>The units-per-inch offset in the placeable header.</summary>
    private const int UnitsOffset = 14;

    /// <summary>The reserved field offset in the placeable header.</summary>
    private const int ReservedOffset = UnitsOffset + sizeof(ushort);

    /// <summary>The version field offset in the standard header.</summary>
    private const int VersionOffset = sizeof(uint);

    /// <summary>The size field offset in the standard header.</summary>
    private const int SizeOffset = VersionOffset + sizeof(ushort);

    /// <summary>The object count offset in the standard header.</summary>
    private const int ObjectCountOffset = SizeOffset + sizeof(uint);

    /// <summary>The largest-record size field in the standard header.</summary>
    private const int LargestRecordOffset = ObjectCountOffset + sizeof(ushort);

    /// <summary>The standard type for metafiles held in memory.</summary>
    private const ushort MemoryMetafile = 0x0001;

    /// <summary>The standard type for metafiles stored on disk.</summary>
    private const ushort DiskMetafile = 0x0002;

    /// <summary>The version without device independent bitmap support.</summary>
    private const ushort Version100 = 0x0100;

    /// <summary>The version with device independent bitmap support.</summary>
    private const ushort Version300 = 0x0300;

    /// <summary>Tests the Aldus signature or the type, length and version words of a standard header.</summary>
    /// <param name="data">The input bytes.</param>
    /// <returns>Whether the prefix identifies a WMF metafile.</returns>
    internal static bool Matches(ReadOnlySpan<byte> data) => IsPlaceable(data) || IsStandard(data);

    /// <summary>Detects the leading placeable signature (MS-WMF §2.3.2.3).</summary>
    /// <param name="data">The input bytes.</param>
    /// <returns>Whether the placeable signature is present.</returns>
    internal static bool IsPlaceable(ReadOnlySpan<byte> data) =>
        data.Length >= sizeof(uint) && BinaryPrimitives.ReadUInt32LittleEndian(data) == PlaceableSignature;

    /// <summary>Writes a 96-dpi placeable frame and a standard version 3 disk metafile header.</summary>
    /// <param name="destination">The space for the two headers.</param>
    /// <param name="size">The dimensions, within the signed 16-bit coordinate range.</param>
    /// <param name="recordBytes">The total size of all records, including EOF.</param>
    /// <param name="largestRecordWords">The length of the largest record in 16-bit words.</param>
    internal static void Write(Span<byte> destination, ImageSize size, int recordBytes, uint largestRecordWords)
    {
        destination[..CombinedBytes].Clear();
        BinaryPrimitives.WriteUInt32LittleEndian(destination, PlaceableSignature);
        BinaryPrimitives.WriteInt16LittleEndian(destination[RightOffset..], (short)size.Width);
        BinaryPrimitives.WriteInt16LittleEndian(destination[BottomOffset..], (short)size.Height);
        BinaryPrimitives.WriteUInt16LittleEndian(destination[UnitsOffset..], WmfFrame.PixelsPerInch);
        BinaryPrimitives.WriteUInt16LittleEndian(destination[ChecksumOffset..], ComputeChecksum(destination));

        var main = destination[PlaceableBytes..];
        BinaryPrimitives.WriteUInt16LittleEndian(main, DiskMetafile);
        BinaryPrimitives.WriteUInt16LittleEndian(main[sizeof(ushort)..], HeaderWords);
        BinaryPrimitives.WriteUInt16LittleEndian(main[VersionOffset..], Version300);
        BinaryPrimitives.WriteUInt32LittleEndian(main[SizeOffset..], (uint)((HeaderBytes + recordBytes) / sizeof(ushort)));
        BinaryPrimitives.WriteUInt32LittleEndian(main[LargestRecordOffset..], largestRecordWords);
    }

    /// <summary>Validates both headers and the declared record range.</summary>
    /// <param name="data">The metafile bytes.</param>
    /// <returns>The validated header.</returns>
    /// <exception cref="InvalidDataException">The header, frame, or declared record range is invalid.</exception>
    internal static WmfHeader Read(ReadOnlySpan<byte> data)
    {
        if (!IsPlaceable(data))
        {
            return ReadStandard(data, 0, default, 0);
        }

        if (data.Length < PlaceableBytes)
        {
            throw new InvalidDataException("The WMF placeable header is truncated.");
        }

        ValidateChecksum(data);
        var frame = WmfParameters.ReadFrame(data[FrameOffset..]);
        var units = BinaryPrimitives.ReadUInt16LittleEndian(data[UnitsOffset..]);
        var reserved = BinaryPrimitives.ReadUInt32LittleEndian(data[ReservedOffset..]);
        if (frame.IsEmpty || units == 0 || reserved != 0)
        {
            throw new InvalidDataException("The WMF placeable frame is invalid.");
        }

        return ReadStandard(data, PlaceableBytes, frame, units);
    }

    /// <summary>Checks the standard WMF header and declared stream length.</summary>
    /// <param name="data">The full input.</param>
    /// <param name="offset">The position of the standard header.</param>
    /// <param name="frame">The placeable frame, if present.</param>
    /// <param name="units">The placeable unit count per inch, if present.</param>
    /// <returns>The record stream and object table limits.</returns>
    /// <exception cref="InvalidDataException">The type, version, or declared record range is invalid.</exception>
    private static WmfHeader ReadStandard(ReadOnlySpan<byte> data, int offset, WmfBounds frame, int units)
    {
        var standard = data[offset..];
        if (standard.Length < HeaderBytes || !IsStandard(standard))
        {
            throw new InvalidDataException("The standard WMF header is invalid.");
        }

        var words = BinaryPrimitives.ReadUInt32LittleEndian(standard[SizeOffset..]);
        if (words < MinimumWords || words > standard.Length / sizeof(ushort))
        {
            throw new InvalidDataException("The WMF file size exceeds the input or omits the end record.");
        }

        var objectCount = BinaryPrimitives.ReadUInt16LittleEndian(standard[ObjectCountOffset..]);
        return new(offset + HeaderBytes, offset + ((int)words * sizeof(ushort)), objectCount, frame, units);
    }

    /// <summary>Matches the fixed fields in a standard header.</summary>
    /// <param name="data">The bytes from the start of the standard header.</param>
    /// <returns>Whether the input starts with a supported header.</returns>
    private static bool IsStandard(ReadOnlySpan<byte> data) =>
        data.Length >= SizeOffset && BinaryPrimitives.ReadUInt16LittleEndian(data) is MemoryMetafile or DiskMetafile
        && BinaryPrimitives.ReadUInt16LittleEndian(data[sizeof(ushort)..]) == HeaderWords
        && BinaryPrimitives.ReadUInt16LittleEndian(data[VersionOffset..]) is Version100 or Version300;

    /// <summary>Checks the XOR of the ten preceding placeable header words.</summary>
    /// <param name="data">The placeable header followed by the standard metafile.</param>
    /// <exception cref="InvalidDataException">The stored checksum differs from the computed checksum.</exception>
    private static void ValidateChecksum(ReadOnlySpan<byte> data)
    {
        if (BinaryPrimitives.ReadUInt16LittleEndian(data[ChecksumOffset..]) != ComputeChecksum(data))
        {
            throw new InvalidDataException("The WMF placeable header checksum does not match.");
        }
    }

    /// <summary>Computes the XOR of the ten words before the placeable checksum field.</summary>
    /// <param name="data">The placeable header bytes.</param>
    /// <returns>The checksum.</returns>
    private static ushort ComputeChecksum(ReadOnlySpan<byte> data)
    {
        ushort checksum = 0;
        for (var offset = 0; offset < ChecksumOffset; offset += sizeof(ushort))
        {
            checksum ^= BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);
        }

        return checksum;
    }
}
