// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using static HyperCodecs.Tests.EmfTestFile;

namespace HyperCodecs.Tests;

/// <summary>Checks the metafile header, the record framing and the end record.</summary>
public sealed class EmfHeaderTests
{
    /// <summary>The offset of the right device bound.</summary>
    private const int RightOffset = BoundsOffset + 8;

    /// <summary>The offset of the left device bound.</summary>
    private const int LeftOffset = BoundsOffset;

    /// <summary>Reads the sample page size.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_SampleFile_ReturnsTheBounds(CancellationToken cancellationToken) =>
        await Assert.That(EmfImages.GetSize(Create(), cancellationToken)).IsEqualTo(Size);

    /// <summary>Reads a header that carries a UTF-16 description before its first record.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_HeaderWithDescription_PlaysTheRecords(CancellationToken cancellationToken)
    {
        var file = CreateWithDescription("Test", Brush(1, RedReference), Select(Stock | 0x08), Select(1), Rectangle(1, 1, 0x05, 0x05));

        await Assert.That(Pixel(Render(file, cancellationToken), 0x02, 0x02)).IsEqualTo(Red);
    }

    /// <summary>Refuses a description that points outside the header.</summary>
    /// <param name="count">The declared character count.</param>
    /// <param name="offset">The declared offset.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x01U, 0x04U)]
    [Arguments(0x01U, 0x58U)]
    [Arguments(0x01U, 0x7FU)]
    [Arguments(0x7FFFFFFFU, 0x58U)]
    public async Task GetSize_DescriptionOutsideTheHeader_ThrowsInvalidData(uint count, uint offset, CancellationToken cancellationToken)
    {
        var file = Create();
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(DescriptionCountOffset), count);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(DescriptionOffsetOffset), offset);

        await Assert.That(() => EmfImages.GetSize(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Ignores a description that is missing its count or its offset.</summary>
    /// <param name="count">The declared character count.</param>
    /// <param name="offset">The declared offset.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x01U, 0U)]
    [Arguments(0U, 0x7FU)]
    public async Task GetSize_IncompleteDescription_IsIgnored(uint count, uint offset, CancellationToken cancellationToken)
    {
        var file = Create();
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(DescriptionCountOffset), count);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(DescriptionOffsetOffset), offset);

        await Assert.That(EmfImages.GetSize(file, cancellationToken)).IsEqualTo(Size);
    }

    /// <summary>Refuses bounds that are reversed or too wide to count.</summary>
    /// <param name="left">The left bound.</param>
    /// <param name="right">The right bound.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x05, 0x03)]
    [Arguments(int.MinValue, int.MaxValue)]
    [Arguments(0, 0x7FFFFFF0)]
    public async Task GetSize_UnusableBounds_ThrowsInvalidData(int left, int right, CancellationToken cancellationToken)
    {
        var file = Create();
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(LeftOffset), left);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(RightOffset), right);

        await Assert.That(() => EmfImages.GetSize(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses a header with a wrong type, signature, length, size or record count.</summary>
    /// <param name="offset">The offset of the field to change.</param>
    /// <param name="value">The new value.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x00, 0x02U)]
    [Arguments(0x04, 0x50U)]
    [Arguments(0x28, 0x1234U)]
    [Arguments(FileLengthOffset, 0x30U)]
    [Arguments(RecordCountOffset, 0x01U)]
    [Arguments(RecordCountOffset, 0x7FFFU)]
    public async Task GetSize_DamagedHeaderField_ThrowsInvalidData(int offset, uint value, CancellationToken cancellationToken)
    {
        var file = Create();
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(offset), value);

        await Assert.That(() => EmfImages.GetSize(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses input shorter than the base header.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_ShorterThanTheHeader_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var file = Create();

        await Assert.That(() => EmfImages.GetSize(file.AsSpan(0, HeaderLength - 1), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses an output buffer that is too small or overlaps the input.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BadDestination_ThrowsArgumentException(CancellationToken cancellationToken)
    {
        var file = Create();
        var small = new byte[Size.RedGreenBlueAlphaByteCount - 1];
        var large = Create(Record(CommentType, [0x300, .. new uint[0xC0]]));

        await Assert.That(() => EmfImages.Decode(file, small, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => EmfImages.Decode(large, large, cancellationToken)).Throws<ArgumentException>();
    }

    /// <summary>Refuses a control record that appears before the declared end.</summary>
    /// <param name="type">The control record type.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(HeaderType)]
    [Arguments(EndType)]
    public async Task Decode_ControlRecordBeforeTheEnd_ThrowsInvalidData(uint type, CancellationToken cancellationToken)
    {
        var file = Create(Record(type, 0, 0));

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses a record whose length is too small, unaligned or past the end of the file.</summary>
    /// <param name="length">The declared record length.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x04U)]
    [Arguments(0x0AU)]
    [Arguments(0x7FFFU)]
    public async Task Decode_BadRecordLength_ThrowsInvalidData(uint length, CancellationToken cancellationToken)
    {
        var file = Create(Record(SaveType, 0));
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(HeaderLength + 0x04), length);

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses a file whose last record is not the end record or does not finish the file.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_MisplacedEnd_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var notEnd = CreateWithEnd(DefaultHandles, Record(SaveType, 0, 0, 0, 0));
        var longEnd = CreateWithEnd(DefaultHandles, TrailingEnd());

        await Assert.That(() => Render(notEnd, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(() => Render(longEnd, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Accepts or refuses the palette that an end record may carry.</summary>
    /// <param name="count">The palette entry count.</param>
    /// <param name="offset">The palette offset.</param>
    /// <param name="valid">Whether the end record is accepted.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0U, 0U, true)]
    [Arguments(0U, 0x7FU, true)]
    [Arguments(0x01U, 0x10U, true)]
    [Arguments(0x01U, 0x0CU, false)]
    [Arguments(0x01U, 0x7FU, false)]
    [Arguments(0x02U, 0x10U, false)]
    public async Task Decode_EndRecordPalette_MustFitTheRecord(uint count, uint offset, bool valid, CancellationToken cancellationToken)
    {
        var file = CreateWithEnd(DefaultHandles, Record(EndType, count, offset, 0, 0x18));

        // The end record is 24 bytes: prefix, count, offset, one palette entry and the trailing size.
        if (valid)
        {
            await Assert.That(Render(file, cancellationToken).Length).IsEqualTo(Width * Height);
        }
        else
        {
            await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Refuses a record that holds too little for the end layout.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ShortEndRecord_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var file = CreateWithEnd(DefaultHandles, Record(EndType, 0, 0x08));

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Builds an end record whose declared length stops before the end of the file.</summary>
    /// <returns>The record bytes.</returns>
    private static byte[] TrailingEnd()
    {
        var end = Record(EndType, 0, 0x10, EndLength, 0, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(end.AsSpan(0x04), EndLength);
        return end;
    }
}
