// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.JpegXr;

namespace HyperCodecs.Tests;

/// <summary>Checks the JPEG XR file header and image directory against damaged and unusual files.</summary>
public sealed class JpegXrContainerTests
{
    /// <summary>The byte element type.</summary>
    private const ushort ByteField = 1;

    /// <summary>The ASCII element type, which scalars do not allow.</summary>
    private const ushort AsciiField = 2;

    /// <summary>The 16-bit element type.</summary>
    private const ushort ShortField = 3;

    /// <summary>The 32-bit element type.</summary>
    private const ushort LongField = 4;

    /// <summary>The pixel format tag.</summary>
    private const ushort FormatTag = 0xBC01;

    /// <summary>The orientation tag.</summary>
    private const ushort OrientationTag = 0xBC02;

    /// <summary>The width tag.</summary>
    private const ushort WidthTag = 0xBC80;

    /// <summary>The height tag.</summary>
    private const ushort HeightTag = 0xBC81;

    /// <summary>The image offset tag.</summary>
    private const ushort ImageOffsetTag = 0xBCC0;

    /// <summary>The image length tag.</summary>
    private const ushort ImageLengthTag = 0xBCC1;

    /// <summary>The alpha offset tag.</summary>
    private const ushort AlphaOffsetTag = 0xBCC2;

    /// <summary>The alpha length tag.</summary>
    private const ushort AlphaLengthTag = 0xBCC3;

    /// <summary>The number of bytes after the directory.</summary>
    private const uint DataBytes = 16;

    /// <summary>The length of a pixel format identifier.</summary>
    private const uint FormatLength = 16;

    /// <summary>The offset of the pixel format identifier.</summary>
    private const uint FormatPointer = 8;

    /// <summary>The width and height of the test image.</summary>
    private const uint Edge = 16;

    /// <summary>The flip-both orientation code.</summary>
    private const uint FlipBoth = 3;

    /// <summary>An orientation code beyond the defined range.</summary>
    private const uint UnknownOrientation = 9;

    /// <summary>A directory offset inside the header.</summary>
    private const uint EarlyDirectory = 4;

    /// <summary>An odd directory offset.</summary>
    private const uint OddDirectory = 25;

    /// <summary>The number of bytes of the file header.</summary>
    private const int HeaderBytes = 8;

    /// <summary>An entry count that is larger than the file.</summary>
    private const ushort HugeEntryCount = 1000;

    /// <summary>An element count that is not one.</summary>
    private const uint TwoElements = 2;

    /// <summary>A file version the reader does not know.</summary>
    private const byte FutureVersion = 2;

    /// <summary>A tag that is not part of the known set.</summary>
    private const ushort UnknownTag = 0xBC03;

    /// <summary>The pixel format identifier of the test files.</summary>
    private static readonly Guid RedGreenBlueFormat = new("6fddc324-4e03-4bfe-b185-3d77768dc90d");

    /// <summary>Reads the location from a valid file.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Read_BasicDirectory_ReturnsTheImageRange(CancellationToken cancellationToken)
    {
        var location = Read(File(Basic()), cancellationToken);
        await Assert.That(location.Size).IsEqualTo(new((int)Edge, (int)Edge));
        await Assert.That(location.ImageOffset).IsEqualTo(JpegXrTestContainer.DataOffset(Basic().Length));
        await Assert.That(location.ImageLength).IsEqualTo((int)DataBytes);
        await Assert.That(location.AlphaLength).IsEqualTo(0);
        await Assert.That(location.Orientation).IsEqualTo(JpegXrOrientation.Identity);
    }

    /// <summary>Reports the length of a separate alpha stream.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Read_AlphaStream_ReportsItsLength(CancellationToken cancellationToken)
    {
        var entries = Settle([.. Basic(), Scalar(AlphaOffsetTag, 0), Scalar(AlphaLengthTag, DataBytes)]);
        var location = Read(File(entries), cancellationToken);
        await Assert.That(location.AlphaLength).IsEqualTo((int)DataBytes);
    }

    /// <summary>Rejects an alpha offset that has no length.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Read_AlphaOffsetWithoutLength_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var entries = Settle([.. Basic(), Scalar(AlphaOffsetTag, 0)]);
        await Assert.That(() => Read(File(entries), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Treats a zero length as the rest of the file.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Read_ZeroLength_ExtendsToTheEndOfTheFile(CancellationToken cancellationToken)
    {
        var entries = Basic();
        Set(entries, ImageLengthTag, 0);
        var location = Read(File(entries), cancellationToken);
        await Assert.That(location.ImageLength).IsEqualTo((int)DataBytes);
    }

    /// <summary>Accepts byte and short scalars and maps the orientation.</summary>
    /// <param name="type">The scalar type of the orientation.</param>
    /// <param name="code">The orientation code.</param>
    /// <param name="expected">The orientation the reader reports.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(ByteField, FlipBoth, FlipBoth)]
    [Arguments(ShortField, FlipBoth, FlipBoth)]
    [Arguments(LongField, UnknownOrientation, 0U)]
    public async Task Read_OrientationScalar_MapsTheCode(ushort type, uint code, uint expected, CancellationToken cancellationToken)
    {
        var entries = Settle(
        [
            Format(),
            new(OrientationTag, type, 1, code),
            Scalar(WidthTag, Edge),
            Scalar(HeightTag, Edge),
            Scalar(ImageOffsetTag, 0),
            Scalar(ImageLengthTag, DataBytes),
        ]);
        var location = Read(File(entries), cancellationToken);
        await Assert.That(location.Orientation).IsEqualTo((JpegXrOrientation)expected);
    }

    /// <summary>Rejects scalars with the wrong count or type.</summary>
    /// <param name="type">The scalar type.</param>
    /// <param name="count">The element count.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(LongField, TwoElements)]
    [Arguments(AsciiField, 1U)]
    public async Task Read_InvalidScalar_ThrowsInvalidData(ushort type, uint count, CancellationToken cancellationToken)
    {
        var entries = Basic();
        entries[1] = new(WidthTag, type, count, Edge);
        await Assert.That(() => Read(File(entries), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects dimensions of zero and above the signed range.</summary>
    /// <param name="width">The stored width.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(0U)]
    [Arguments(uint.MaxValue)]
    public async Task Read_InvalidDimension_ThrowsInvalidData(uint width, CancellationToken cancellationToken)
    {
        var entries = Basic();
        entries[1] = Scalar(WidthTag, width);
        await Assert.That(() => Read(File(entries), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects tags that repeat or go backwards.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Read_TagsOutOfOrder_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var entries = Basic();
        entries[2] = Scalar(WidthTag, Edge);
        await Assert.That(() => Read(File(entries), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Ignores tags it does not know.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Read_UnknownTag_IsIgnored(CancellationToken cancellationToken)
    {
        var basic = Basic();
        var withUnknown = Settle([basic[0], Scalar(UnknownTag, 1), basic[1], basic[2], basic[3], basic[4]]);
        var location = Read(File(withUnknown), cancellationToken);
        await Assert.That(location.ImageLength).IsEqualTo((int)DataBytes);
    }

    /// <summary>Rejects a directory without a pixel format.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Read_MissingPixelFormat_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var entries = Settle(Basic().Skip(1).ToArray());
        await Assert.That(() => Read(File(entries), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a pixel format entry with the wrong type, count or offset.</summary>
    /// <param name="type">The element type.</param>
    /// <param name="count">The element count.</param>
    /// <param name="offset">The offset of the identifier.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(LongField, FormatLength, FormatPointer)]
    [Arguments(ByteField, 1U, FormatPointer)]
    [Arguments(ByteField, FormatLength, 0U)]
    [Arguments(ByteField, FormatLength, uint.MaxValue)]
    public async Task Read_InvalidPixelFormat_ThrowsInvalidData(ushort type, uint count, uint offset, CancellationToken cancellationToken)
    {
        var entries = Basic();
        entries[0] = new(FormatTag, type, count, offset);
        await Assert.That(() => Read(File(entries), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects codestream ranges outside the file.</summary>
    /// <param name="offset">The image offset.</param>
    /// <param name="length">The image length.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(0U, DataBytes)]
    [Arguments(uint.MaxValue, DataBytes)]
    [Arguments(90U, DataBytes + 1)]
    public async Task Read_StreamOutsideTheFile_ThrowsInvalidData(uint offset, uint length, CancellationToken cancellationToken)
    {
        var entries = Basic();
        entries[3] = Scalar(ImageOffsetTag, offset);
        entries[4] = Scalar(ImageLengthTag, length);
        await Assert.That(() => Read(File(entries), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a file shorter than its header.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Read_TruncatedHeader_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var file = File(Basic());
        await Assert.That(() => JpegXrContainer.Read(file.AsSpan(0, HeaderBytes - 1), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a file version it does not know.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Read_UnknownVersion_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var file = File(Basic());
        JpegXrTestContainer.SetVersion(file, FutureVersion);
        await Assert.That(() => JpegXrContainer.Read(file, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects directory offsets that are early, odd or beyond the file.</summary>
    /// <param name="offset">The directory offset.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(EarlyDirectory)]
    [Arguments(OddDirectory)]
    [Arguments(uint.MaxValue)]
    public async Task Read_InvalidDirectoryOffset_ThrowsInvalidData(uint offset, CancellationToken cancellationToken)
    {
        var file = File(Basic());
        JpegXrTestContainer.SetDirectoryOffset(file, offset);
        await Assert.That(() => JpegXrContainer.Read(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an empty directory and one that is longer than the file.</summary>
    /// <param name="count">The entry count.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments((ushort)0)]
    [Arguments(HugeEntryCount)]
    public async Task Read_InvalidEntryCount_ThrowsInvalidData(ushort count, CancellationToken cancellationToken)
    {
        var file = File(Basic());
        JpegXrTestContainer.SetEntryCount(file, count);
        await Assert.That(() => JpegXrContainer.Read(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Recognises the file signature.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Matches_SignatureOrOtherBytes_ReportsTheSignature()
    {
        await Assert.That(JpegXrContainer.Matches(File(Basic()))).IsTrue();
        await Assert.That(JpegXrContainer.Matches("II"u8)).IsFalse();
        await Assert.That(JpegXrContainer.Matches("MM\0"u8)).IsFalse();
    }

    /// <summary>Creates the format entry.</summary>
    /// <returns>The entry.</returns>
    private static JpegXrDirectoryEntry Format() => new(FormatTag, ByteField, FormatLength, FormatPointer);

    /// <summary>Creates a 32-bit scalar entry.</summary>
    /// <param name="tag">The tag.</param>
    /// <param name="value">The value.</param>
    /// <returns>The entry.</returns>
    private static JpegXrDirectoryEntry Scalar(ushort tag, uint value) => new(tag, LongField, 1, value);

    /// <summary>Creates the directory of a basic image: format, size and codestream range.</summary>
    /// <returns>The entries.</returns>
    private static JpegXrDirectoryEntry[] Basic() => Settle(
    [
        Format(),
        Scalar(WidthTag, Edge),
        Scalar(HeightTag, Edge),
        Scalar(ImageOffsetTag, 0),
        Scalar(ImageLengthTag, DataBytes),
    ]);

    /// <summary>Points the image and alpha offsets at the first byte after the directory.</summary>
    /// <param name="entries">The entries.</param>
    /// <returns>The same entries.</returns>
    private static JpegXrDirectoryEntry[] Settle(JpegXrDirectoryEntry[] entries)
    {
        var offset = (uint)JpegXrTestContainer.DataOffset(entries.Length);
        Set(entries, ImageOffsetTag, offset);
        Set(entries, AlphaOffsetTag, offset);
        return entries;
    }

    /// <summary>Replaces the value of the entry with a tag, if the directory has one.</summary>
    /// <param name="entries">The entries.</param>
    /// <param name="tag">The tag.</param>
    /// <param name="value">The new value.</param>
    private static void Set(JpegXrDirectoryEntry[] entries, ushort tag, uint value)
    {
        for (var index = 0; index < entries.Length; index++)
        {
            if (entries[index].Tag == tag)
            {
                entries[index] = Scalar(tag, value);
            }
        }
    }

    /// <summary>Writes a file with a directory and sixteen bytes of codestream.</summary>
    /// <param name="entries">The directory.</param>
    /// <returns>The file bytes.</returns>
    private static byte[] File(JpegXrDirectoryEntry[] entries) =>
        JpegXrTestContainer.Build(entries, RedGreenBlueFormat.ToByteArray(), new byte[(int)DataBytes]);

    /// <summary>Reads the location from a file.</summary>
    /// <param name="file">The file.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The location.</returns>
    private static JpegXrLocation Read(byte[] file, CancellationToken cancellationToken) => JpegXrContainer.Read(file, cancellationToken);
}
