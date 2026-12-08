// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.Pict.PictTestFile;

namespace HyperCodecs.Tests.Pict;

/// <summary>Checks the dispatch of state, comment and reserved operation codes.</summary>
public sealed class PictOperationCodesTests
{
    /// <summary>The width and height of the sample picture.</summary>
    private const int Side = 0x01;

    /// <summary>The number of payload bytes that follow a counted length in the sample records.</summary>
    private const int CountedBytes = 0x04;

    /// <summary>The short comment operation code.</summary>
    private const int ShortComment = 0xA0;

    /// <summary>The long comment operation code.</summary>
    private const int LongComment = 0xA1;

    /// <summary>The QuickDraw color constant of cyan.</summary>
    private const int Cyan = 0x45;

    /// <summary>The QuickDraw color constant of magenta.</summary>
    private const int Magenta = 0x89;

    /// <summary>The QuickDraw color constant of yellow.</summary>
    private const int Yellow = 0x111;

    /// <summary>The first operation code of a long reserved record.</summary>
    private const int LongRecord = 0xD0;

    /// <summary>The compressed QuickTime operation code.</summary>
    private const int CompressedQuickTime = 0x8200;

    /// <summary>The uncompressed QuickTime operation code.</summary>
    private const int UncompressedQuickTime = 0x8201;

    /// <summary>The size of a long record that does not fit in a signed integer.</summary>
    private const uint HugeRecord = 0xFFFFFFFF;

    /// <summary>Sets the foreground and background to each of the original QuickDraw colors.</summary>
    /// <param name="operationCode">The foreground or background operation code.</param>
    /// <param name="constant">The QuickDraw color constant.</param>
    /// <param name="expected">The expected pixel.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ForegroundCode, 0x1E, WhitePixel)]
    [Arguments(ForegroundCode, 0x21, BlackPixel)]
    [Arguments(ForegroundCode, Cyan, 0xFF00FFFF)]
    [Arguments(ForegroundCode, Magenta, 0xFFFF00FF)]
    [Arguments(ForegroundCode, 0xCD, RedPixel)]
    [Arguments(ForegroundCode, Yellow, 0xFFFFFF00)]
    [Arguments(ForegroundCode, 0x155, GreenPixel)]
    [Arguments(ForegroundCode, 0x199, BluePixel)]
    [Arguments(BackgroundCode, 0xCD, RedPixel)]
    public async Task Decode_OriginalColorConstants_SetTheColor(int operationCode, int constant, uint expected, CancellationToken cancellationToken)
    {
        var verb = operationCode == ForegroundCode ? PaintRectangle : EraseRectangle;
        var pixels = Render(Picture(Square(Side), Operation(operationCode, Long((uint)constant)), Shape(verb, 0, 0, Side, Side)), cancellationToken);

        await Assert.That(At(pixels, Side, 0, 0)).IsEqualTo(expected);
    }

    /// <summary>Refuses a color constant that is not one of the eight original system colors.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_UnknownColorConstant_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var picture = Picture(Square(Side), Operation(ForegroundCode, Long(1)));

        await Assert.That(() => Render(picture, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Skips the passive state records of the original QuickDraw by their fixed sizes.</summary>
    /// <param name="operationCode">The state operation code.</param>
    /// <param name="payloadBytes">The size of the payload.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x00, 0)]
    [Arguments(0x03, 0x02)]
    [Arguments(0x04, 1)]
    [Arguments(0x05, 0x02)]
    [Arguments(0x06, 0x04)]
    [Arguments(0x0D, 0x02)]
    [Arguments(0x10, 0x08)]
    [Arguments(0x15, 0x02)]
    [Arguments(0x16, 0x02)]
    [Arguments(0x17, 0)]
    [Arguments(0x18, 0)]
    [Arguments(0x19, 0)]
    [Arguments(0x1D, 0x06)]
    [Arguments(0x1E, 0)]
    [Arguments(0x1F, 0x06)]
    public async Task Decode_PassiveState_SkipsItsPayload(int operationCode, int payloadBytes, CancellationToken cancellationToken)
    {
        var pixels = Render(Picture(Square(Side), Operation(operationCode, new byte[payloadBytes]), Shape(PaintRectangle, 0, 0, Side, Side)), cancellationToken);

        await Assert.That(Changed(pixels)).IsEqualTo(1);
    }

    /// <summary>Skips short and long comments.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_Comments_AreSkipped(CancellationToken cancellationToken)
    {
        var pixels = Render(
            Picture(
                Square(Side),
                Operation(ShortComment, Words(0x07)),
                Operation(LongComment, [.. Words(0x07, 0x05), 1, 0x02, 0x03, 0x04, 0x05]),
                Shape(PaintRectangle, 0, 0, Side, Side)),
            cancellationToken);

        await Assert.That(Changed(pixels)).IsEqualTo(1);
    }

    /// <summary>Skips reserved records whose payload starts with a byte count word.</summary>
    /// <param name="operationCode">The reserved operation code.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x24)]
    [Arguments(0x27)]
    [Arguments(0x2C)]
    [Arguments(0x2F)]
    [Arguments(0x92)]
    [Arguments(0x97)]
    [Arguments(0x9C)]
    [Arguments(0x9F)]
    [Arguments(0xA2)]
    [Arguments(0xAF)]
    public async Task Decode_CountedReservedRecord_SkipsTheCountedBytes(int operationCode, CancellationToken cancellationToken)
    {
        var pixels = Render(
            Picture(Square(Side), Operation(operationCode, [.. Words(CountedBytes), .. new byte[CountedBytes]]), Shape(PaintRectangle, 0, 0, Side, Side)),
            cancellationToken);

        await Assert.That(Changed(pixels)).IsEqualTo(1);
    }

    /// <summary>Skips reserved arc and polygon verbs.</summary>
    /// <param name="operationCode">The reserved operation code.</param>
    /// <param name="size">The size of the payload, or of the counted data.</param>
    /// <param name="counted">Whether the payload starts with a count word.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x65, 0x0C, false)]
    [Arguments(0x67, 0x0C, false)]
    [Arguments(0x6D, 0x04, false)]
    [Arguments(0x6F, 0x04, false)]
    [Arguments(0x75, 0x06, true)]
    [Arguments(0x77, 0x06, true)]
    [Arguments(0x7D, 0, false)]
    [Arguments(0x7F, 0, false)]
    public async Task Decode_ReservedShapeVerb_SkipsItsPayload(int operationCode, int size, bool counted, CancellationToken cancellationToken)
    {
        var payload = counted ? Words(size).Concat(new byte[CountedBytes]).ToArray() : new byte[size];
        var pixels = Render(Picture(Square(Side), Operation(operationCode, payload), Shape(PaintRectangle, 0, 0, Side, Side)), cancellationToken);

        await Assert.That(Changed(pixels)).IsEqualTo(1);
    }

    /// <summary>Refuses state records that the player cannot honor, and real arcs, polygons and text, which it does not draw.</summary>
    /// <param name="operationCode">The operation code.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x0C)]
    [Arguments(0x11)]
    [Arguments(0x12)]
    [Arguments(0x13)]
    [Arguments(0x14)]
    [Arguments(0x1C)]
    [Arguments(0x20)]
    [Arguments(0x23)]
    [Arguments(0x28)]
    [Arguments(0x2B)]
    [Arguments(0x60)]
    [Arguments(0x64)]
    [Arguments(0x68)]
    [Arguments(0x6C)]
    [Arguments(0x70)]
    [Arguments(0x74)]
    [Arguments(0x78)]
    [Arguments(0x7C)]
    [Arguments(CompressedQuickTime)]
    [Arguments(UncompressedQuickTime)]
    public async Task Decode_UnsupportedOperation_ThrowsNotSupported(int operationCode, CancellationToken cancellationToken)
    {
        var picture = Picture(Square(Side), Operation(operationCode));

        await Assert.That(() => Render(picture, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Skips reserved byte-sized codes that have no payload or a long payload.</summary>
    /// <param name="operationCode">The reserved operation code.</param>
    /// <param name="hasLength">Whether the record has a four-byte length and a payload.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0xB0, false)]
    [Arguments(0xCF, false)]
    [Arguments(LongRecord, true)]
    [Arguments(0xFE, true)]
    [Arguments(0x8000, false)]
    [Arguments(0x80FF, false)]
    [Arguments(0x8100, true)]
    [Arguments(0x81FF, true)]
    public async Task Decode_ReservedRecordWithoutCountWord_SkipsByKind(int operationCode, bool hasLength, CancellationToken cancellationToken)
    {
        var payload = hasLength ? Long(CountedBytes).Concat(new byte[CountedBytes]).ToArray() : [];
        var pixels = Render(Picture(Square(Side), Operation(operationCode, payload), Shape(PaintRectangle, 0, 0, Side, Side)), cancellationToken);

        await Assert.That(Changed(pixels)).IsEqualTo(1);
    }

    /// <summary>Skips reserved word-sized codes whose size is in the upper byte.</summary>
    /// <param name="operationCode">The reserved operation code.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x0100)]
    [Arguments(0x0300)]
    public async Task Decode_WordSizedReservedRecord_SkipsTwoBytesPerUnit(int operationCode, CancellationToken cancellationToken)
    {
        var pixels = Render(Picture(Square(Side), Operation(operationCode, new byte[(operationCode >> 0x08) * sizeof(ushort)]), Shape(PaintRectangle, 0, 0, Side, Side)), cancellationToken);

        await Assert.That(Changed(pixels)).IsEqualTo(1);
    }

    /// <summary>Refuses a long reserved record that is larger than a signed integer or than the picture.</summary>
    /// <param name="length">The declared length.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(HugeRecord)]
    [Arguments(0x7FFFU)]
    public async Task Decode_OversizedLongRecord_ThrowsInvalidData(uint length, CancellationToken cancellationToken)
    {
        var picture = Picture(Square(Side), Operation(LongRecord, Long(length)));

        await Assert.That(() => Render(picture, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses extension records in a version 1 picture.</summary>
    /// <param name="operationCode">The operation code.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x24)]
    [Arguments(0x9A)]
    [Arguments(0xB0)]
    public async Task Decode_ExtensionInVersionOne_ThrowsNotSupported(int operationCode, CancellationToken cancellationToken)
    {
        var picture = PictureOne(Square(Side), OperationOne(operationCode));

        await Assert.That(() => Render(picture, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Plays state records in a version 1 picture.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_VersionOneStateRecords_AreSkippedByByteCode(CancellationToken cancellationToken)
    {
        var pixels = Render(
            PictureOne(Square(Side), OperationOne(0x04, 0), OperationOne(0x03, 0, 0), OperationOne(PaintRectangle, Words(0, 0, Side, Side))),
            cancellationToken);

        await Assert.That(Changed(pixels)).IsEqualTo(1);
    }
}
