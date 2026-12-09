// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using static HyperCodecs.Tests.EmfPlusTestFile;

namespace HyperCodecs.Tests;

/// <summary>Checks the outer EMF framing of an EMF+ file: header, comments and end marker.</summary>
public sealed class EmfPlusMetafileTests
{
    /// <summary>The offset of the first record after the base header.</summary>
    private const int FirstRecordOffset = 0x58;

    /// <summary>The offset of the EMF signature.</summary>
    private const int SignatureOffset = 0x28;

    /// <summary>The offset of the file length field.</summary>
    private const int FileLengthOffset = 0x30;

    /// <summary>The offset of the header record size field.</summary>
    private const int HeaderSizeOffset = 0x04;

    /// <summary>The offset of the right device bound.</summary>
    private const int RightOffset = 0x10;

    /// <summary>The EMF record type for a comment.</summary>
    private const uint EmfComment = 0x46;

    /// <summary>Fills the page from a clear and a rectangle spread over two comments.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_RecordsInSeveralComments_PlaysThemInOrder(CancellationToken cancellationToken)
    {
        var file = Create(
            Side,
            Side,
            Comment(Header(VersionTwo), Record(ClearType, 0, Words(BlueArgb))),
            EmfRecord(0x21, []),
            Comment(Record(CommentType, 0, Words(1)), Rectangle(RedArgb, 1, 1, 0x02, 0x02), Record(EndType)),
            End());

        var pixels = Render(file, cancellationToken);

        await Assert.That(Pixel(pixels, 0, 0)).IsEqualTo(BluePixel);
        await Assert.That(Pixel(pixels, 1, 1)).IsEqualTo(RedPixel);
        await Assert.That(Pixel(pixels, 0x03, 0x03)).IsEqualTo(BluePixel);
    }

    /// <summary>Stretches the device bounds over a larger output.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_LargerOutput_ScalesTheDeviceBounds(CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Rectangle(RedArgb, 0, 0, 0x04, 0x04)), cancellationToken, Side * 0x02);

        await Assert.That(pixels[(0x07 * Side * 0x02) + 0x07]).IsEqualTo(RedPixel);
        await Assert.That(pixels[(0x08 * Side * 0x02) + 0x08]).IsEqualTo(0U);
    }

    /// <summary>Refuses a file whose EMF header is short, mistyped or inconsistent.</summary>
    /// <param name="kind">Which defect to build.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("short")]
    [Arguments("type")]
    [Arguments("signature")]
    [Arguments("length")]
    [Arguments("header-size")]
    [Arguments("empty-width")]
    [Arguments("empty-height")]
    public async Task Render_DamagedEmfHeader_ThrowsInvalidData(string kind, CancellationToken cancellationToken)
    {
        var file = Simple();
        file = kind switch
        {
            "short" => file[..(FirstRecordOffset - 1)],
            "type" => With(file, 0, 0x02),
            "signature" => With(file, SignatureOffset, 0x1234),
            "length" => With(file, FileLengthOffset, 0x40),
            "header-size" => With(file, HeaderSizeOffset, 0x50),
            "empty-width" => With(file, RightOffset, uint.MaxValue - 1),
            _ => With(file, RightOffset + 0x04, uint.MaxValue - 1),
        };

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses a file that does not start with an EMF+ comment.</summary>
    /// <param name="kind">Which first record to use.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("saved-state")]
    [Arguments("other-comment")]
    [Arguments("short-comment-data")]
    public async Task Render_FirstRecordIsNotEmfPlus_ThrowsNotSupported(string kind, CancellationToken cancellationToken)
    {
        var first = kind switch
        {
            "saved-state" => EmfRecord(0x21, []),
            "other-comment" => EmfRecord(EmfComment, Words(0x08, 0x11223344, 0x55667788)),
            _ => EmfRecord(EmfComment, Words(0x03, 0x11223344)),
        };

        await Assert.That(() => Render(Create(Side, Side, first, End()), cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Refuses a comment whose declared length does not fit its record.</summary>
    /// <param name="length">The declared data length.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x7FU)]
    [Arguments(0U)]
    public async Task Render_CommentLengthDoesNotFit_ThrowsInvalidData(uint length, CancellationToken cancellationToken)
    {
        var file = Simple();
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(FirstRecordOffset + 0x08), length);

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses a comment record that has no room for its length field.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_CommentWithoutLength_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var file = Create(Side, Side, EmfRecord(EmfComment, []), End());

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses outer records with a cut-off header, a bad length or an unaligned length.</summary>
    /// <param name="kind">Which defect to build.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("no-record")]
    [Arguments("cut-header")]
    [Arguments("tiny-length")]
    [Arguments("long-length")]
    [Arguments("unaligned-length")]
    public async Task Render_DamagedOuterRecord_ThrowsInvalidData(string kind, CancellationToken cancellationToken)
    {
        var first = Comment(Header(), Record(EndType));
        var second = With(EmfRecord(0x21, []), 0x04, kind switch
        {
            "tiny-length" => 0x04U,
            "long-length" => 0x7FFFU,
            _ => 0x0AU,
        });
        var file = kind switch
        {
            "no-record" => Create(Side, Side),
            "cut-header" => With([.. Create(Side, Side, first), 0x01, 0x02, 0x03], FileLengthOffset, (uint)(Create(Side, Side, first).Length + 0x03)),
            _ => Create(Side, Side, first, second, End()),
        };

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses a bad end marker or a missing one.</summary>
    /// <param name="kind">Which defect to build.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("short-end")]
    [Arguments("record-after-end")]
    [Arguments("no-plus-end")]
    [Arguments("no-end")]
    public async Task Render_DamagedEndMarker_ThrowsInvalidData(string kind, CancellationToken cancellationToken)
    {
        var closed = Comment(Header(), Record(EndType));
        var open = Comment(Header());
        var file = kind switch
        {
            "short-end" => Create(Side, Side, closed, EmfRecord(0x0E, Words(0))),
            "record-after-end" => Create(Side, Side, closed, End(), EmfRecord(0x21, [])),
            "no-plus-end" => Create(Side, Side, open, End()),
            _ => Create(Side, Side, closed),
        };

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Stops before reading when cancellation was requested.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_CancelledToken_ThrowsOperationCanceled()
    {
        var file = Simple();
        var cancelled = new CancellationToken(canceled: true);

        await Assert.That(() => Render(file, cancelled)).Throws<OperationCanceledException>();
    }

    /// <summary>Changes a four-byte field of a copy of a file.</summary>
    /// <param name="file">The file.</param>
    /// <param name="offset">The field offset.</param>
    /// <param name="value">The new value.</param>
    /// <returns>The changed copy.</returns>
    private static byte[] With(byte[] file, int offset, uint value)
    {
        var copy = file.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(copy.AsSpan(offset), value);
        return copy;
    }
}
