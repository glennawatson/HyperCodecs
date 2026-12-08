// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks the CIPA APP1 layout and preservation of TIFF metadata and opaque fields.</summary>
public sealed class ExifMetadataWriterTests
{
    /// <summary>The TIFF directory array position of the primary Orientation field value.</summary>
    private const int OrientationPosition = 18;

    /// <summary>The Exif directory array position of the MakerNote element count.</summary>
    private const int MakerCountPosition = 44;

    /// <summary>The Exif directory array position of the MakerNote value or pointer.</summary>
    private const int MakerValuePosition = 48;

    /// <summary>The TIFF offset of the out-of-line MakerNote value.</summary>
    private const int MakerDataPosition = 56;

    /// <summary>The MakerNote tag in the Exif directory.</summary>
    private const ushort MakerNote = 0x927C;

    /// <summary>The size of the Exif APP1 segment prefix, including the marker.</summary>
    private const int PrefixBytes = 10;

    /// <summary>The largest TIFF block allowed by JPEG's 16-bit segment length.</summary>
    private const int MaximumTiffBytes = ushort.MaxValue - PrefixBytes + sizeof(ushort);

    /// <summary>The number of cases for the reproducible writer property.</summary>
    private const int GeneratedCases = 128;

    /// <summary>The longest generated opaque MakerNote.</summary>
    private const int MaximumNoteBytes = 512;

    /// <summary>A reproducible CsCheck seed.</summary>
    private const string Seed = "0000007mYRGG";

    /// <summary>A big-endian TIFF block with orientation, an Exif directory pointer and opaque MakerNote data.</summary>
    private const string BigEndianBlock =
        "4D4D002A00000008000201120003000000010006000087690004000000010000002600000000"
        + "0001927C00070000000600000038000000000BADF00DBEEF";

    /// <summary>The same hand-authored Exif block in little-endian byte order.</summary>
    private const string LittleEndianBlock =
        "49492A0008000000020012010300010000000600000069870400010000002600000000000000"
        + "01007C9207000600000038000000000000000BADF00DBEEF";

    /// <summary>Checks the exact APP1 marker, segment-relative length and in-place MakerNote.</summary>
    /// <param name="cancellationToken">Cancels metadata reading and writing.</param>
    /// <returns>A task representing the asynchronous checks.</returns>
    [Test]
    public async Task WriteJpegApplication1_AppendsCompleteSegmentAfterSoi(CancellationToken cancellationToken)
    {
        var metadata = ExifMetadataReader.Read(Convert.FromHexString(BigEndianBlock), cancellationToken);
        var output = new ArrayBufferWriter<byte>();
        output.Write(Convert.FromHexString("FFD8"));
        ExifMetadataWriter.WriteJpegApplication1(in metadata, output, cancellationToken);
        output.Write(Convert.FromHexString("FFD9"));

        const string Prefix = "FFD8FFE10046457869660000";
        await Assert.That(Convert.ToHexString(output.WrittenSpan)).IsEqualTo($"{Prefix}{BigEndianBlock}FFD9");
        var found = ExifMetadataReader.TryReadJpeg(output.WrittenMemory, cancellationToken, out var restored);
        await Assert.That(found).IsTrue();
        await Assert.That(restored.Orientation).IsEqualTo(ExifOrientation.RightTop);
    }

    /// <summary>Checks that a TIFF write strips the Exif identifier but does not edit its underlying TIFF.</summary>
    /// <param name="cancellationToken">Cancels reading and writing.</param>
    /// <returns>A task representing the asynchronous checks.</returns>
    [Test]
    public async Task WriteTiff_ExifPayloadPreservesOriginalBytes(CancellationToken cancellationToken)
    {
        var prefixed = Convert.FromHexString($"457869660000{LittleEndianBlock}");
        var metadata = ExifMetadataReader.Read(prefixed, cancellationToken);
        var output = new ArrayBufferWriter<byte>();
        ExifMetadataWriter.WriteTiff(in metadata, output, cancellationToken);
        await Assert.That(Convert.ToHexString(output.WrittenSpan)).IsEqualTo(LittleEndianBlock);
    }

    /// <summary>Checks the exact upper bound of the APP1 length field.</summary>
    /// <param name="overLimit">Whether the block is one byte over the limit.</param>
    /// <param name="cancellationToken">Cancels reading and writing.</param>
    /// <returns>A task representing the asynchronous checks.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WriteJpegApplication1_SegmentLimitDoesNotWrap(bool overLimit, CancellationToken cancellationToken)
    {
        var original = Convert.FromHexString(BigEndianBlock);
        var full = new byte[MaximumTiffBytes + (overLimit ? 1 : 0)];
        original.AsSpan().CopyTo(full);
        var metadata = ExifMetadataReader.Read(full, cancellationToken);
        var output = new ArrayBufferWriter<byte>();
        if (overLimit)
        {
            await Assert.That(() => ExifMetadataWriter.WriteJpegApplication1(in metadata, output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(output.WrittenCount).IsEqualTo(0);
            return;
        }

        ExifMetadataWriter.WriteJpegApplication1(in metadata, output, cancellationToken);
        var fieldLength = BinaryPrimitives.ReadUInt16BigEndian(output.WrittenSpan[sizeof(ushort)..]);
        await Assert.That(fieldLength).IsEqualTo(ushort.MaxValue);
        await Assert.That(output.WrittenSpan[PrefixBytes..].SequenceEqual(full)).IsTrue();
    }

    /// <summary>Checks that TIFF primary raster fields cannot be reframed as Exif APP1.</summary>
    /// <param name="cancellationToken">Cancels reading and writing.</param>
    /// <returns>A task representing the asynchronous checks.</returns>
    [Test]
    public async Task WriteJpegApplication1_PrimaryStripOffsetIsRejectedWithoutWriting(CancellationToken cancellationToken)
    {
        var original = Convert.FromHexString("49492A0008000000010011010400010000001A000000000000002A");
        var metadata = ExifMetadataReader.Read(original, cancellationToken);
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => ExifMetadataWriter.WriteJpegApplication1(in metadata, output, cancellationToken)).Throws<NotSupportedException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks that the thumbnail strip layout remains valid inside the APP1 segment.</summary>
    /// <param name="cancellationToken">Cancels reading and writing.</param>
    /// <returns>A task representing the asynchronous checks.</returns>
    [Test]
    public async Task WriteJpegApplication1_UncompressedThumbnailPreservesStripBytes(CancellationToken cancellationToken)
    {
        var original = Convert.FromHexString(ExifMetadataReaderTests.UncompressedThumbnail);
        var metadata = ExifMetadataReader.Read(original, cancellationToken);
        var output = new ArrayBufferWriter<byte>();
        ExifMetadataWriter.WriteJpegApplication1(in metadata, output, cancellationToken);
        var restored = ExifMetadataReader.Read(output.WrittenMemory[sizeof(uint)..], cancellationToken);
        await Assert.That(restored.ThumbnailStripCount).IsEqualTo(metadata.ThumbnailStripCount);
        await Assert.That(Convert.ToHexString(restored.GetThumbnailStrip(1, cancellationToken).Span)).IsEqualTo("445566");
    }

    /// <summary>Checks that the writer detects damaged strip data before advancing.</summary>
    /// <param name="cancellationToken">Cancels reading and writing.</param>
    /// <returns>A task representing the asynchronous checks.</returns>
    [Test]
    public async Task WriteJpegApplication1_ThumbnailStripOutsideBlockIsRejectedWithoutWriting(CancellationToken cancellationToken)
    {
        var original = Convert.FromHexString(ExifMetadataReaderTests.UncompressedThumbnail);
        var metadata = ExifMetadataReader.Read(original.AsMemory(0, original.Length - 1), cancellationToken);
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => ExifMetadataWriter.WriteJpegApplication1(in metadata, output, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks that APP1 cannot include another page after IFD1.</summary>
    /// <param name="cancellationToken">Cancels reading and writing.</param>
    /// <returns>A task representing the asynchronous checks.</returns>
    [Test]
    public async Task WriteJpegApplication1_ExtraTiffPageIsRejectedWithoutWriting(CancellationToken cancellationToken)
    {
        const int NextPagePointer = 0x40;
        const uint FirstDirectory = 8;
        var original = Convert.FromHexString(ExifMetadataReaderTests.UncompressedThumbnail);
        BinaryPrimitives.WriteUInt32LittleEndian(original.AsSpan(NextPagePointer), FirstDirectory);
        var metadata = ExifMetadataReader.Read(original, cancellationToken);
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => ExifMetadataWriter.WriteJpegApplication1(in metadata, output, cancellationToken)).Throws<NotSupportedException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks that a default snapshot or cancelled call does not advance the writer.</summary>
    /// <returns>A task representing the asynchronous checks.</returns>
    [Test]
    public async Task WriteTiff_DefaultOrCancelledSnapshotWritesNothing()
    {
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => ExifMetadataWriter.WriteTiff(default, output, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        var cancelled = new CancellationToken(canceled: true);
        await Assert.That(() => ExifMetadataWriter.WriteTiff(default, output, cancelled)).Throws<OperationCanceledException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks both byte orders, every orientation, and inline and indirect opaque values.</summary>
    /// <param name="cancellationToken">Cancels the generated cases.</param>
    /// <returns>A task representing the asynchronous checks.</returns>
    [Test]
    public async Task WriteJpegApplication1_GeneratedMetadataPreservesAllBytes(CancellationToken cancellationToken)
    {
        var cases = Gen.Select(
            Gen.Bool,
            Gen.Int[(int)ExifOrientation.TopLeft, (int)ExifOrientation.LeftBottom],
            Gen.OneOf(Gen.Byte.Array[1, sizeof(uint)], Gen.Byte.Array[sizeof(uint) + 1, MaximumNoteBytes]),
            static (littleEndian, orientation, note) => new MetadataCase(littleEndian, (ExifOrientation)orientation, note));
        cases.Sample(sample => IsRoundTrip(in sample, cancellationToken), seed: Seed, iter: GeneratedCases, threads: 1);
        await Assert.That(cancellationToken.IsCancellationRequested).IsFalse();
    }

    /// <summary>Writes and opens a generated block, then checks its value and layout.</summary>
    /// <param name="sample">The generated orientation and opaque note.</param>
    /// <param name="cancellationToken">Cancels each codec operation.</param>
    /// <returns>Whether the original input and its fields are preserved.</returns>
    private static bool IsRoundTrip(in MetadataCase sample, CancellationToken cancellationToken)
    {
        var original = MakeBlock(in sample);
        var metadata = ExifMetadataReader.Read(original, cancellationToken);
        var output = new ArrayBufferWriter<byte>();
        ExifMetadataWriter.WriteJpegApplication1(in metadata, output, cancellationToken);
        var restored = ExifMetadataReader.Read(output.WrittenMemory[sizeof(uint)..], cancellationToken);
        return output.WrittenSpan[PrefixBytes..].SequenceEqual(original)
            && restored.IsLittleEndian == sample.LittleEndian
            && restored.Orientation == sample.Orientation
            && restored.TryGetTag(ExifDirectory.Exif, MakerNote, cancellationToken, out var note)
            && note.Data.Span.SequenceEqual(sample.Note);
    }

    /// <summary>Places generated values into the independently laid out TIFF template.</summary>
    /// <param name="sample">The generated values.</param>
    /// <returns>The TIFF block in the requested byte order.</returns>
    private static byte[] MakeBlock(in MetadataCase sample)
    {
        var template = Convert.FromHexString(sample.LittleEndian ? LittleEndianBlock : BigEndianBlock);
        var inlined = sample.Note.Length <= sizeof(uint);
        var output = new byte[MakerDataPosition + (inlined ? 0 : sample.Note.Length)];
        template.AsSpan(0, MakerDataPosition).CopyTo(output);
        if (sample.LittleEndian)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(output.AsSpan(OrientationPosition), (ushort)sample.Orientation);
            BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(MakerCountPosition), (uint)sample.Note.Length);
        }
        else
        {
            BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(OrientationPosition), (ushort)sample.Orientation);
            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(MakerCountPosition), (uint)sample.Note.Length);
        }

        if (inlined)
        {
            output.AsSpan(MakerValuePosition, sizeof(uint)).Clear();
        }

        sample.Note.AsSpan().CopyTo(output.AsSpan(inlined ? MakerValuePosition : MakerDataPosition));
        return output;
    }

    /// <summary>A generated byte order, orientation and opaque Exif value.</summary>
    /// <param name="LittleEndian">Whether the TIFF block is little endian.</param>
    /// <param name="Orientation">The primary image orientation.</param>
    /// <param name="Note">The bytes in the MakerNote field.</param>
    private readonly record struct MetadataCase(bool LittleEndian, ExifOrientation Orientation, byte[] Note);
}
