// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks segment headers, stripes, page association, streaming lengths and intermediate region bookkeeping.</summary>
public sealed class Jbig2StreamStructureTests
{
    /// <summary>The page width and height.</summary>
    private const int Side = 8;

    /// <summary>The striping field of a page with four-row stripes.</summary>
    private const ushort Striped = 0x8004;

    /// <summary>The page height marker for an unknown height.</summary>
    private const uint UnknownHeight = uint.MaxValue;

    /// <summary>The second page number.</summary>
    private const uint SecondPage = 2;

    /// <summary>The segment type of an end-of-file marker.</summary>
    private const byte EndOfFile = 51;

    /// <summary>The segment type of an immediate text region, which cannot have an unknown length.</summary>
    private const byte ImmediateText = 6;

    /// <summary>The segment type of an extension.</summary>
    private const byte Extension = 62;

    /// <summary>The reference count byte that selects the long form with a count of three.</summary>
    private const uint LongFormCount = 0xE0000003;

    /// <summary>The refinement flags byte that selects the compact template.</summary>
    private const byte CompactFlag = 0x01;

    /// <summary>The height a region header declares for the unknown-length trailer tests.</summary>
    private const uint DeclaredRows = 4;

    /// <summary>A trailer row count that is above the declared height.</summary>
    private const uint ExcessRows = 5;

    /// <summary>Gets the marker that ends an arithmetic generic region of unknown length.</summary>
    private static ReadOnlySpan<byte> ArithmeticMarker => [0xFF, 0xAC];

    /// <summary>Gets the adaptive pixel bytes of generic template zero.</summary>
    private static ReadOnlySpan<byte> Adaptive => [0x03, 0xFF, 0xFD, 0xFF, 0x02, 0xFE, 0xFE, 0xFE];

    /// <summary>Gets a doubly modified read stream of four white rows of ten pixels, with its end-of-block marker.</summary>
    private static ReadOnlySpan<byte> WhiteRowsWithEndOfBlock => [0xF0, 0x01, 0x00, 0x10];

    /// <summary>Rejects an unknown stripe layout.</summary>
    /// <param name="height">The page height.</param>
    /// <param name="first">The end row of the first stripe.</param>
    /// <param name="second">The end row of the second stripe.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    [Arguments(UnknownHeight, 3U, 3U)]
    [Arguments(UnknownHeight, 3U, 100U)]
    [Arguments(6U, 3U, 6U)]
    public async Task Decode_InvalidStripeEnds_ThrowsInvalidData(uint height, uint first, uint second, CancellationToken cancellationToken)
    {
        var source = Jbig2TestStream.Join(
            Page(height),
            Jbig2TestStream.EndOfStripe(Jbig2TestStream.SecondSegment, first),
            Jbig2TestStream.EndOfStripe(Jbig2TestStream.ThirdSegment, second));
        await Assert.That(() => Decode(source, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("stripe end row");
    }

    /// <summary>Rejects an invalid first stripe end.</summary>
    /// <param name="end">The end row.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    [Arguments(0x7FFFFFFFU)]
    [Arguments(0xFFFFFFFFU)]
    public async Task Decode_HugeStripeEnd_ThrowsInvalidData(uint end, CancellationToken cancellationToken)
    {
        var source = Jbig2TestStream.Join(Page(UnknownHeight), Jbig2TestStream.EndOfStripe(Jbig2TestStream.SecondSegment, end));
        await Assert.That(() => Decode(source, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("stripe end row");
    }

    /// <summary>Skips segments of another page and shared segments that precede the page information.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the page is decoded.</returns>
    [Test]
    public async Task Decode_SegmentsOfOtherPages_AreSkipped(CancellationToken cancellationToken)
    {
        var shared = Jbig2TestStream.Segment(Jbig2TestStream.FirstSegment, Extension, 0, [0x00, 0x00, 0x00, 0x01]);
        var other = Jbig2TestStream.Segment(Jbig2TestStream.ThirdSegment, Extension, SecondPage, [0x00, 0x00, 0x00, 0x01]);
        var page = Jbig2TestStream.Segment(Jbig2TestStream.SecondSegment, SegmentPayloads.PageInformation, Jbig2TestStream.FirstPage, Jbig2TestStream.PageInformation(Side, Side, 0, 0));
        var destination = new byte[Side];
        var size = Jbig2Images.DecodeEmbeddedBilevel(Jbig2TestStream.Join(shared, page, other), [], Jbig2TestStream.FirstPage, destination, cancellationToken);
        await Assert.That(size).IsEqualTo(new(Side, Side));
    }

    /// <summary>Skips a shared segment that precedes the page information when the page is not named.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the page is decoded.</returns>
    [Test]
    public async Task DecodeEmbeddedBilevel_UnnamedPageAfterSharedSegment_DecodesThePage(CancellationToken cancellationToken)
    {
        var shared = Jbig2TestStream.Segment(Jbig2TestStream.FirstSegment, Extension, 0, [0x00, 0x00, 0x00, 0x01]);
        var page = Jbig2TestStream.Segment(Jbig2TestStream.SecondSegment, SegmentPayloads.PageInformation, Jbig2TestStream.FirstPage, Jbig2TestStream.PageInformation(Side, Side, 0, 0));
        var destination = new byte[Side];
        Jbig2Images.DecodeEmbeddedBilevel(Jbig2TestStream.Join(shared, page), [], new(Side, Side), destination, Jbig2PdfReadMode.Strict, cancellationToken);
        await Assert.That(destination).Contains(byte.MaxValue);
    }

    /// <summary>Rejects an end-of-file marker that names a page.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_EndOfFileWithPage_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = Jbig2TestStream.Join(Page(Side), Jbig2TestStream.Segment(Jbig2TestStream.SecondSegment, EndOfFile, Jbig2TestStream.FirstPage, []));
        await Assert.That(() => Decode(source, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("end-of-file");
    }

    /// <summary>Rejects an extended reference count below five.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_ShortExtendedReferenceCount_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var header = new byte[sizeof(uint) + 1 + sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(header, Jbig2TestStream.SecondSegment);
        header[sizeof(uint)] = Extension;
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(sizeof(uint) + 1), LongFormCount);
        var source = Jbig2TestStream.Join(Page(Side), header);
        await Assert.That(() => Decode(source, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("too small");
    }

    /// <summary>Rejects segments of unknown length that cannot have one.</summary>
    /// <param name="type">The segment type.</param>
    /// <param name="length">The number of payload bytes.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    [Arguments(ImmediateText, 40)]
    [Arguments(SegmentPayloads.ImmediateGeneric, 3)]
    public async Task Decode_UnknownLengthOnWrongSegment_ThrowsInvalidData(byte type, int length, CancellationToken cancellationToken)
    {
        var source = Jbig2TestStream.Join(Page(Side), UnknownLengthSegment(type, new byte[length]));
        await Assert.That(() => Decode(source, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("unknown length");
    }

    /// <summary>Rejects a trailer row count that exceeds the declared height.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_TrailerRowsAboveHeight_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = Jbig2TestStream.Join(Page(Side), UnknownLengthSegment(SegmentPayloads.ImmediateGeneric, ArithmeticRegion(DeclaredRows, [0x00, 0x00], ExcessRows)));
        await Assert.That(() => Decode(source, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("row count");
    }

    /// <summary>Decodes a region of unknown length whose trailer reports no rows.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the page is decoded.</returns>
    [Test]
    public async Task Decode_TrailerWithNoRows_LeavesPageWhite(CancellationToken cancellationToken)
    {
        var source = Jbig2TestStream.Join(Page(Side), UnknownLengthSegment(SegmentPayloads.ImmediateGeneric, ArithmeticRegion(DeclaredRows, [0x00, 0x00], 0)));
        var destination = new byte[Side];
        _ = Jbig2Images.DecodeEmbeddedBilevel(source, [], Jbig2TestStream.FirstPage, destination, cancellationToken);
        await Assert.That(destination).IsEquivalentTo(Enumerable.Repeat(byte.MaxValue, Side).ToArray());
    }

    /// <summary>Rejects a doubly modified read region whose terminator does not follow its end-of-block marker.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_StreamingMmrWithExtraBytes_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        byte[] data = [.. WhiteRowsWithEndOfBlock, 0xAA, 0x00, 0x00, 0x00, 0x00, 0x00, 0x04];
        byte[] payload = [.. Jbig2TestStream.Region(Side, Side, 0, 0, 0), SegmentPayloads.ModifiedModifiedReadFlag, .. data];
        var source = Jbig2TestStream.Join(Page(Side), UnknownLengthSegment(SegmentPayloads.ImmediateGeneric, payload));
        await Assert.That(() => Decode(source, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("MMR terminator");
    }

    /// <summary>Rejects refinements whose reference count or reference is invalid.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the streams are rejected.</returns>
    [Test]
    public async Task Decode_BadRefinementReferences_ThrowInvalidData(CancellationToken cancellationToken)
    {
        var generic = Jbig2RefinementEncoder.GenericRegion(new byte[Side * Side], Side, (0, 0), GenericRegions.Replace);

        var blank = new byte[Side * Side];
        byte[] refinement = [.. Jbig2TestStream.Region(Side, Side, 0, 0, GenericRegions.Replace), CompactFlag, .. Jbig2RefinementEncoder.Encode(blank, blank, Side, true, false)];
        const byte first = (byte)Jbig2TestStream.SecondSegment;
        const byte second = (byte)Jbig2TestStream.ThirdSegment;
        var firstIntermediate = Jbig2TestStream.Segment(Jbig2TestStream.SecondSegment, SegmentPayloads.IntermediateGeneric, Jbig2TestStream.FirstPage, generic);
        var secondIntermediate = Jbig2TestStream.Segment(Jbig2TestStream.ThirdSegment, SegmentPayloads.IntermediateGeneric, Jbig2TestStream.FirstPage, generic);

        var duplicate = Jbig2TestStream.Join(Page(Side), firstIntermediate, firstIntermediate);
        await Assert.That(() => Decode(duplicate, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("duplicate intermediate");

        var tooMany = Jbig2TestStream.Join(
            Page(Side),
            firstIntermediate,
            secondIntermediate,
            Jbig2TestStream.Segment(Jbig2TestStream.FourthSegment, SegmentPayloads.ImmediateRefinement, Jbig2TestStream.FirstPage, refinement, first, second));
        await Assert.That(() => Decode(tooMany, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("number of references");

        var orphan = Jbig2TestStream.Join(
            Page(Side),
            Jbig2TestStream.Segment(Jbig2TestStream.SecondSegment, SegmentPayloads.IntermediateRefinement, Jbig2TestStream.FirstPage, refinement));
        await Assert.That(() => Decode(orphan, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("number of references");

        var missing = Jbig2TestStream.Join(
            Page(Side),
            Jbig2TestStream.Segment(Jbig2TestStream.SecondSegment, SegmentPayloads.ImmediateRefinement, Jbig2TestStream.FirstPage, refinement, (byte)Jbig2TestStream.FirstSegment));
        await Assert.That(() => Decode(missing, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("available intermediate");

        var consumed = Jbig2TestStream.Join(
            Page(Side),
            firstIntermediate,
            Jbig2TestStream.Segment(Jbig2TestStream.ThirdSegment, SegmentPayloads.ImmediateRefinement, Jbig2TestStream.FirstPage, refinement, (byte)Jbig2TestStream.SecondSegment),
            Jbig2TestStream.Segment(Jbig2TestStream.FourthSegment, SegmentPayloads.ImmediateRefinement, Jbig2TestStream.FirstPage, refinement, (byte)Jbig2TestStream.SecondSegment));
        await Assert.That(() => Decode(consumed, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("available intermediate");
    }

    /// <summary>Builds the page information segment.</summary>
    /// <param name="height">The page height, or the unknown marker.</param>
    /// <returns>The segment bytes.</returns>
    private static byte[] Page(uint height) => Jbig2TestStream.Segment(
        Jbig2TestStream.FirstSegment,
        SegmentPayloads.PageInformation,
        Jbig2TestStream.FirstPage,
        Jbig2TestStream.PageInformation(Side, height, Jbig2TestStream.OverrideFlag, Striped));

    /// <summary>Builds a segment whose header declares an unknown length.</summary>
    /// <param name="type">The segment type.</param>
    /// <param name="data">The payload.</param>
    /// <returns>The segment bytes.</returns>
    private static byte[] UnknownLengthSegment(byte type, byte[] data)
    {
        var segment = Jbig2TestStream.Segment(Jbig2TestStream.SecondSegment, type, Jbig2TestStream.FirstPage, data);
        BinaryPrimitives.WriteUInt32BigEndian(segment.AsSpan(sizeof(uint) + 1 + 1 + 1, sizeof(uint)), SegmentPayloads.UnknownLength);
        return segment;
    }

    /// <summary>Builds an arithmetic generic region of unknown length with a row count trailer.</summary>
    /// <param name="declaredHeight">The height in the region header.</param>
    /// <param name="entropy">The arithmetic bytes before the marker.</param>
    /// <param name="rows">The actual row count in the trailer.</param>
    /// <returns>The payload.</returns>
    private static byte[] ArithmeticRegion(uint declaredHeight, byte[] entropy, uint rows)
    {
        var trailer = new byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(trailer, rows);
        return [.. Jbig2TestStream.Region(Side, declaredHeight, 0, 0, 0), 0x00, .. Adaptive, .. entropy, .. ArithmeticMarker, .. trailer];
    }

    /// <summary>Decodes a stream into a packed page.</summary>
    /// <param name="source">The stream.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void Decode(byte[] source, CancellationToken cancellationToken) =>
        Jbig2Images.DecodeEmbeddedBilevel(source, [], Jbig2TestStream.FirstPage, new byte[Side * Side], cancellationToken);
}
