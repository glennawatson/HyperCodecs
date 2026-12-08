// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks the placement, reference and streaming rules of JBIG2 segments.</summary>
public sealed class Jbig2SegmentRuleTests
{
    /// <summary>The page width and height.</summary>
    private const int Side = 8;

    /// <summary>The file flags for a sequential file with no page count.</summary>
    private const byte SequentialUnknownPages = 0x03;

    /// <summary>The flags of a generic region that uses template one.</summary>
    private const byte TemplateOne = 0x02;

    /// <summary>The page flag that makes the default pixel black.</summary>
    private const byte BlackDefault = 0x04;

    /// <summary>The declared rows of the streaming region.</summary>
    private const uint Rows = 4;

    /// <summary>The offset of the data length in a header without references.</summary>
    private const int LengthOffset = sizeof(uint) + 3;

    /// <summary>The number of an extension segment that is repeated.</summary>
    private const uint RepeatedNumber = 2;

    /// <summary>The bytes of one red-green-blue-alpha pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>One opaque black pixel.</summary>
    private static readonly byte[] OpaqueBlack = [0, 0, 0, byte.MaxValue];

    /// <summary>The standalone file signature.</summary>
    private static readonly byte[] Signature = [0x97, 0x4A, 0x42, 0x32, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Rejects standalone segments whose numbers do not increase.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task that completes after the file is rejected.</returns>
    [Test]
    public async Task TryRead_RepeatedSegmentNumber_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var segment = Jbig2TestStream.Segment(RepeatedNumber, SegmentPayloads.Extension, 0, [0x00, 0x00, 0x00, 0x01]);
        var file = Jbig2TestStream.Join(Signature, [SequentialUnknownPages], segment, segment);
        await Assert.That(() =>
        {
            var reader = new Jbig2SegmentReader(file, false, cancellationToken);
            _ = reader.TryRead(out _, cancellationToken);
            _ = reader.TryRead(out _, cancellationToken);
        }).Throws<InvalidDataException>().WithMessageContaining("not increasing");
    }

    /// <summary>Rejects page markers that carry data and page segments that belong to no page.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the streams are rejected.</returns>
    [Test]
    public async Task Decode_BadMarkerSegments_ThrowInvalidData(CancellationToken cancellationToken)
    {
        var withData = Jbig2TestStream.Join(Page(), Jbig2TestStream.Segment(Jbig2TestStream.SecondSegment, SegmentPayloads.EndOfPage, Jbig2TestStream.FirstPage, [0x00]));
        await Assert.That(() => Decode(withData, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("no data or references");

        var unplaced = Jbig2TestStream.Join(Page(), Jbig2TestStream.Segment(Jbig2TestStream.SecondSegment, SegmentPayloads.EndOfStripe, 0, [0x00, 0x00, 0x00, 0x01]));
        await Assert.That(() => Decode(unplaced, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("no page association");
    }

    /// <summary>Reads a streaming generic region that uses a short template offset list.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the page is decoded.</returns>
    [Test]
    public async Task Decode_StreamingRegionWithShortTemplate_ReadsTrailer(CancellationToken cancellationToken)
    {
        byte[] payload = [.. Jbig2TestStream.Region(Side, Rows, 0, 0, 0), TemplateOne, 0x03, 0xFF, 0x00, 0x00, 0xFF, 0xAC, 0x00, 0x00, 0x00, 0x00];
        var segment = Jbig2TestStream.Segment(Jbig2TestStream.SecondSegment, SegmentPayloads.ImmediateGeneric, Jbig2TestStream.FirstPage, payload);
        BinaryPrimitives.WriteUInt32BigEndian(segment.AsSpan(LengthOffset, sizeof(uint)), SegmentPayloads.UnknownLength);
        var destination = new byte[Side];
        _ = Jbig2Images.DecodeEmbeddedBilevel(Jbig2TestStream.Join(Page(), segment), [], Jbig2TestStream.FirstPage, destination, cancellationToken);
        await Assert.That(destination).IsEquivalentTo(Enumerable.Repeat(byte.MaxValue, Side).ToArray());
    }

    /// <summary>Rejects a halftone region that does not refer to exactly one pattern dictionary.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_HalftoneWithoutPatternReference_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        byte[] payload = [.. Jbig2TestStream.Region(Side, Side, 0, 0, 0), 0x00];
        var halftone = Jbig2TestStream.Segment(Jbig2TestStream.SecondSegment, SegmentPayloads.ImmediateHalftone, Jbig2TestStream.FirstPage, payload);
        await Assert.That(() => Decode(Jbig2TestStream.Join(Page(), halftone), cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("one pattern dictionary");
    }

    /// <summary>Rejects a text region that names a pattern dictionary as its symbols.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_TextReferringToPatternDictionary_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var pattern = Jbig2TestStream.Segment(Jbig2TestStream.SecondSegment, SegmentPayloads.PatternDictionary, Jbig2TestStream.FirstPage, [0x00, 0x01, 0x01, 0x00, 0x00, 0x00, 0x00]);
        byte[] payload = [.. Jbig2TestStream.Region(Side, Side, 0, 0, 0), 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xAC];
        var text = Jbig2TestStream.Segment(Jbig2TestStream.ThirdSegment, SegmentPayloads.ImmediateText, Jbig2TestStream.FirstPage, payload, (byte)Jbig2TestStream.SecondSegment);
        await Assert.That(() => Decode(Jbig2TestStream.Join(Page(), pattern, text), cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("pattern dictionary");
    }

    /// <summary>Rejects page heights that are zero, unknown without stripes, or unknown with no stripe to resolve them.</summary>
    /// <param name="height">The declared page height.</param>
    /// <param name="striping">The striping field.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the streams are rejected.</returns>
    [Test]
    [Arguments(0U, (ushort)0)]
    [Arguments(uint.MaxValue, (ushort)0)]
    [Arguments(uint.MaxValue, (ushort)0x8004)]
    public async Task Decode_UnresolvableHeight_ThrowsInvalidData(uint height, ushort striping, CancellationToken cancellationToken)
    {
        var page = Jbig2TestStream.Segment(
            Jbig2TestStream.FirstSegment,
            SegmentPayloads.PageInformation,
            Jbig2TestStream.FirstPage,
            Jbig2TestStream.PageInformation(Side, height, 0, striping));
        var source = Jbig2TestStream.Join(page, Jbig2TestStream.EndOfPage(Jbig2TestStream.SecondSegment));
        await Assert.That(() => Decode(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Fills an untouched page with a black default pixel in both output forms.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the assertions.</returns>
    [Test]
    public async Task Decode_BlackDefaultPixel_FillsBothOutputForms(CancellationToken cancellationToken)
    {
        var source = Jbig2TestStream.Segment(
            Jbig2TestStream.FirstSegment,
            SegmentPayloads.PageInformation,
            Jbig2TestStream.FirstPage,
            Jbig2TestStream.PageInformation(Side, Side, BlackDefault, 0));
        var packed = new byte[Side * Side];
        _ = Jbig2Images.DecodeEmbeddedBilevel(source, [], Jbig2TestStream.FirstPage, packed, cancellationToken);
        var rgba = new byte[Side * Side * PixelBytes];
        _ = Jbig2Images.DecodeEmbedded(source, Jbig2TestStream.FirstPage, rgba, cancellationToken);

        await Assert.That(packed.Take(Side)).IsEquivalentTo(new byte[Side]);
        await Assert.That(rgba.Take(PixelBytes)).IsEquivalentTo(OpaqueBlack);
    }

    /// <summary>Builds the page information segment.</summary>
    /// <returns>The segment bytes.</returns>
    private static byte[] Page() => Jbig2TestStream.Segment(
        Jbig2TestStream.FirstSegment,
        SegmentPayloads.PageInformation,
        Jbig2TestStream.FirstPage,
        Jbig2TestStream.PageInformation(Side, Side, 0, 0));

    /// <summary>Decodes a stream into a packed page.</summary>
    /// <param name="source">The stream.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void Decode(byte[] source, CancellationToken cancellationToken) =>
        Jbig2Images.DecodeEmbeddedBilevel(source, [], Jbig2TestStream.FirstPage, new byte[Side * Side], cancellationToken);
}
