// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Emf;

/// <summary>The recording bounds and limits of one enhanced metafile.</summary>
/// <param name="Size">The dimensions of the inclusive device bounds.</param>
/// <param name="OriginX">The first recorded device column.</param>
/// <param name="OriginY">The first recorded device row.</param>
/// <param name="HeaderLength">The offset of the first playback record.</param>
/// <param name="RecordCount">The number of records including the header and end marker.</param>
/// <param name="HandleCount">The size of the graphics object table.</param>
internal readonly record struct EmfHeader(ImageSize Size, int OriginX, int OriginY, int HeaderLength, uint RecordCount, int HandleCount)
{
    /// <summary>The minimum size of the original header format.</summary>
    private const int MinimumLength = 88;

    /// <summary>The offset of the EMF signature.</summary>
    private const int SignatureOffset = 40;

    /// <summary>The ENHMETA_SIGNATURE identifier.</summary>
    private const uint Signature = 0x464D4520;

    /// <summary>The header record identifier.</summary>
    private const uint HeaderType = 1;

    /// <summary>The offset of the total metafile length.</summary>
    private const int FileLengthOffset = 48;

    /// <summary>The offset of the record count.</summary>
    private const int RecordCountOffset = 52;

    /// <summary>The offset of the handle table capacity.</summary>
    private const int HandleCountOffset = 56;

    /// <summary>The offset of the first coordinate in the device bounds.</summary>
    private const int BoundsOffset = 8;

    /// <summary>The offset of the description character count.</summary>
    private const int DescriptionCountOffset = 60;

    /// <summary>The offset of the description location.</summary>
    private const int DescriptionOffset = 64;

    /// <summary>Checks the record type together with the signature without using its size fields.</summary>
    /// <param name="source">The encoded data.</param>
    /// <returns>Whether the data identifies EMF.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source) =>
        source.Length >= SignatureOffset + sizeof(uint)
        && EmfRecord.UInt32(source, 0) == HeaderType
        && EmfRecord.UInt32(source, SignatureOffset) == Signature;

    /// <summary>Validates the base header, including the inclusive bounds and file extent.</summary>
    /// <param name="source">The encoded metafile.</param>
    /// <returns>The checked header fields used during playback.</returns>
    /// <exception cref="InvalidDataException">The EMF signature, header, or dimensions are invalid.</exception>
    internal static EmfHeader Read(ReadOnlySpan<byte> source)
    {
        if (source.Length < MinimumLength || !Matches(source))
        {
            throw new InvalidDataException("Invalid enhanced metafile signature or header.");
        }

        var header = EmfRecord.Read(source);
        var recordCount = EmfRecord.UInt32(header, RecordCountOffset);
        ValidateExtent(source, header, recordCount);
        ValidateDescription(header);
        var bounds = EmfRectangle.Read(header[BoundsOffset..]);
        var width = InclusiveLength(bounds.Left, bounds.Right);
        var height = InclusiveLength(bounds.Top, bounds.Bottom);
        var size = new ImageSize(width, height);
        _ = size.RedGreenBlueAlphaByteCount;
        return new(size, bounds.Left, bounds.Top, header.Length, recordCount, EmfRecord.UInt16(header, HandleCountOffset));
    }

    /// <summary>Checks that the header and record count fit the declared file.</summary>
    /// <param name="source">The entire metafile.</param>
    /// <param name="header">The header record.</param>
    /// <param name="count">The declared number of records.</param>
    /// <exception cref="InvalidDataException">The declared record count or extent does not fit the input.</exception>
    private static void ValidateExtent(ReadOnlySpan<byte> source, ReadOnlySpan<byte> header, uint count)
    {
        const int ControlRecordCount = 2;
        if (header.Length < MinimumLength
            || EmfRecord.UInt32(header, FileLengthOffset) != source.Length
            || count < ControlRecordCount
            || count - 1 > (source.Length - header.Length) / EmfRecord.PrefixLength)
        {
            throw new InvalidDataException("Invalid enhanced metafile byte or record count.");
        }
    }

    /// <summary>Checks that the optional UTF-16 description fits its record.</summary>
    /// <param name="header">The header record.</param>
    /// <exception cref="InvalidDataException">The description points outside the header record.</exception>
    private static void ValidateDescription(ReadOnlySpan<byte> header)
    {
        var count = EmfRecord.UInt32(header, DescriptionCountOffset);
        var offset = EmfRecord.UInt32(header, DescriptionOffset);
        if (count != 0 && offset != 0
            && (offset < MinimumLength || offset > header.Length || count > (header.Length - offset) / sizeof(char)))
        {
            throw new InvalidDataException("The enhanced metafile description is out of bounds.");
        }
    }

    /// <summary>Converts an inclusive coordinate interval into a positive pixel length.</summary>
    /// <param name="first">The first pixel coordinate.</param>
    /// <param name="last">The last pixel coordinate.</param>
    /// <returns>The number of pixels in the interval.</returns>
    /// <exception cref="InvalidDataException">The interval is empty, reversed, or too large.</exception>
    private static int InclusiveLength(int first, int last)
    {
        var length = (long)last - first + 1;
        return length is > 0 and <= int.MaxValue
            ? (int)length
            : throw new InvalidDataException("Invalid enhanced metafile bounds.");
    }
}
