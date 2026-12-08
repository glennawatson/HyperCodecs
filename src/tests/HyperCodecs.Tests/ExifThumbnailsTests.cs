// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks how Exif thumbnail directories with missing, mismatched or malformed fields are handled.</summary>
public sealed class ExifThumbnailsTests
{
    /// <summary>The TIFF compression tag.</summary>
    private const ushort CompressionTag = 0x0103;

    /// <summary>The strip offsets tag.</summary>
    private const ushort StripOffsetsTag = 0x0111;

    /// <summary>The strip byte counts tag.</summary>
    private const ushort StripByteCountsTag = 0x0117;

    /// <summary>The JPEG offset tag.</summary>
    private const ushort JpegOffsetTag = 0x0201;

    /// <summary>The JPEG length tag.</summary>
    private const ushort JpegLengthTag = 0x0202;

    /// <summary>The offset of the thumbnail directory in the synthetic blocks.</summary>
    private const int ThumbnailDirectory = 14;

    /// <summary>The size of a directory entry.</summary>
    private const int EntryBytes = 12;

    /// <summary>The Exif code for a JPEG thumbnail.</summary>
    private const uint JpegCompression = 6;

    /// <summary>The field type code of an unsigned 16-bit value.</summary>
    private const ushort ShortType = 3;

    /// <summary>The field type code of an unsigned 32-bit value.</summary>
    private const ushort LongType = 4;

    /// <summary>The number of entries in the directories of the malformed cases.</summary>
    private const int EntryCount = 3;

    /// <summary>The offset of the data that follows the directory of the malformed cases.</summary>
    private const uint DataStart = ThumbnailDirectory + sizeof(ushort) + (EntryCount * EntryBytes) + sizeof(uint);

    /// <summary>A value that fits inside an entry.</summary>
    private const uint InlineValue = 0x00030003;

    /// <summary>Ignores a thumbnail directory that has neither strip tags nor JPEG tags.</summary>
    /// <param name="compression">The compression code in the directory.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1U)]
    [Arguments(JpegCompression)]
    [Arguments(2U)]
    public async Task Read_ThumbnailWithoutLocationTags_HasNoThumbnail(uint compression, CancellationToken cancellationToken)
    {
        var source = Build([new(CompressionTag, ShortType, 1, compression)], []);
        var metadata = ExifMetadataReader.Read(source, cancellationToken);
        await Assert.That(metadata.JpegThumbnail.IsEmpty).IsTrue();
        await Assert.That(metadata.ThumbnailStripCount).IsEqualTo(0);
    }

    /// <summary>Rejects strip fields that disagree in count or have an unusable type.</summary>
    /// <param name="offsetsType">The field type of the strip offsets.</param>
    /// <param name="offsetsCount">The count of the strip offsets.</param>
    /// <param name="lengthsType">The field type of the strip byte counts.</param>
    /// <param name="lengthsCount">The count of the strip byte counts.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((ushort)4, 2U, (ushort)3, 1U)]
    [Arguments((ushort)4, 0U, (ushort)3, 0U)]
    [Arguments((ushort)2, 2U, (ushort)3, 2U)]
    [Arguments((ushort)4, 2U, (ushort)2, 2U)]
    public async Task Read_IncompatibleStripFields_Throws(ushort offsetsType, uint offsetsCount, ushort lengthsType, uint lengthsCount, CancellationToken cancellationToken)
    {
        var source = Build(
            [
                new(CompressionTag, ShortType, 1, 1),
                new(StripOffsetsTag, offsetsType, offsetsCount, offsetsCount > 1 && offsetsType == LongType ? DataStart : InlineValue),
                new(StripByteCountsTag, lengthsType, lengthsCount, InlineValue),
            ],
            new byte[sizeof(ulong)]);
        await Assert.That(() => ExifMetadataReader.Read(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an embedded JPEG that is too short or lacks its start or end marker.</summary>
    /// <param name="jpegHex">The bytes the thumbnail offset and length point at.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("FFD8FF")]
    [Arguments("11223344")]
    [Arguments("FFD8FFE00000")]
    public async Task Read_MalformedJpegThumbnail_Throws(string jpegHex, CancellationToken cancellationToken)
    {
        var jpeg = Convert.FromHexString(jpegHex);
        var source = Build(
            [
                new(CompressionTag, ShortType, 1, JpegCompression),
                new(JpegOffsetTag, LongType, 1, DataStart),
                new(JpegLengthTag, LongType, 1, (uint)jpeg.Length),
            ],
            jpeg);
        await Assert.That(() => ExifMetadataReader.Read(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a request for a thumbnail strip whose stored length is zero.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetThumbnailStrip_ZeroLength_Throws(CancellationToken cancellationToken)
    {
        var source = Build(
            [
                new(CompressionTag, ShortType, 1, 1),
                new(StripOffsetsTag, LongType, 1, DataStart),
                new(StripByteCountsTag, LongType, 1, 0),
            ],
            new byte[sizeof(ulong)]);
        var metadata = ExifMetadataReader.Read(source, cancellationToken);
        await Assert.That(() => metadata.GetThumbnailStrip(0, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Builds a little-endian TIFF block with an empty primary directory and the given thumbnail directory.</summary>
    /// <param name="entries">The thumbnail directory entries.</param>
    /// <param name="data">The bytes stored after the thumbnail directory.</param>
    /// <returns>The TIFF block.</returns>
    private static byte[] Build(Entry[] entries, ReadOnlySpan<byte> data)
    {
        var length = ThumbnailDirectory + sizeof(ushort) + (entries.Length * EntryBytes) + sizeof(uint) + data.Length;
        var source = new byte[length];
        "II*\0"u8.CopyTo(source);
        BinaryPrimitives.WriteUInt32LittleEndian(source.AsSpan(sizeof(uint)), sizeof(ulong));
        BinaryPrimitives.WriteUInt32LittleEndian(source.AsSpan(sizeof(ulong) + sizeof(ushort)), ThumbnailDirectory);
        BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(ThumbnailDirectory), (ushort)entries.Length);
        var position = ThumbnailDirectory + sizeof(ushort);
        foreach (var entry in entries)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(position), entry.Tag);
            BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(position + sizeof(ushort)), entry.Type);
            BinaryPrimitives.WriteUInt32LittleEndian(source.AsSpan(position + sizeof(uint)), entry.Count);
            if (entry.Type == ShortType && entry.Count == 1)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(position + sizeof(ulong)), (ushort)entry.Value);
            }
            else
            {
                BinaryPrimitives.WriteUInt32LittleEndian(source.AsSpan(position + sizeof(ulong)), entry.Value);
            }

            position += EntryBytes;
        }

        data.CopyTo(source.AsSpan(length - data.Length));
        return source;
    }

    /// <summary>Describes one directory entry.</summary>
    /// <param name="Tag">The tag number.</param>
    /// <param name="Type">The field type code.</param>
    /// <param name="Count">The value count.</param>
    /// <param name="Value">The inline value or the offset of the values.</param>
    private sealed record Entry(ushort Tag, ushort Type, uint Count, uint Value);
}
