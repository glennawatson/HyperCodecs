// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks generic refinement regions against the live page and against intermediate regions.</summary>
public sealed class Jbig2RefinementRegionTests
{
    /// <summary>The width of the test page.</summary>
    private const int Width = 12;

    /// <summary>The reserved refinement flag bit.</summary>
    private const byte ReservedFlag = 0x04;

    /// <summary>The refinement flag for the compact template.</summary>
    private const byte CompactFlag = 0x01;

    /// <summary>The refinement flag for typical prediction.</summary>
    private const byte TypicalFlag = 0x02;

    /// <summary>A row with no ink.</summary>
    private const string Blank = "............";

    /// <summary>A row with a full run of ink.</summary>
    private const string Ink = "....######..";

    /// <summary>The page height.</summary>
    private const int Height = 10;

    /// <summary>The adaptive offsets of the thirteen-pixel template.</summary>
    private static readonly byte[] DefaultAdaptive = [0xFF, 0xFF, 0xFF, 0xFF];

    /// <summary>The number of bytes in one packed page row.</summary>
    private static readonly int Stride = BilevelBitmap.GetStride(Width);

    /// <summary>Gets the reference picture, a block of ink in the middle of the page.</summary>
    private static string[] ReferenceRows => [Blank, Blank, Blank, Ink, Ink, Ink, Blank, Blank, Blank, Blank];

    /// <summary>Gets the refined picture, which adds one pixel and removes another.</summary>
    private static string[] OriginalRows => [Blank, ".#..........", Blank, Ink, Ink, "....#####...", Blank, Blank, Blank, Blank];

    /// <summary>Refines an intermediate region, an intermediate refinement and the live page, with each template and prediction mode.</summary>
    /// <param name="compact">Whether the compact template is used.</param>
    /// <param name="typical">Whether typical prediction is used.</param>
    /// <param name="mode">How the reference is supplied.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the page is compared.</returns>
    [Test]
    [Arguments(false, false, Jbig2RefinementReference.Intermediate)]
    [Arguments(false, true, Jbig2RefinementReference.Intermediate)]
    [Arguments(true, false, Jbig2RefinementReference.Intermediate)]
    [Arguments(true, true, Jbig2RefinementReference.Intermediate)]
    [Arguments(false, false, Jbig2RefinementReference.LivePage)]
    [Arguments(false, true, Jbig2RefinementReference.LivePage)]
    [Arguments(true, false, Jbig2RefinementReference.LivePage)]
    [Arguments(true, true, Jbig2RefinementReference.LivePage)]
    [Arguments(true, true, Jbig2RefinementReference.Chained)]
    public async Task Decode_Refinement_ReproducesOriginal(bool compact, bool typical, Jbig2RefinementReference mode, CancellationToken cancellationToken)
    {
        var source = Build(compact, typical, mode, SegmentPayloads.ImmediateRefinement);
        var destination = new byte[Height * Stride];
        _ = Jbig2Images.DecodeEmbeddedBilevel(source, [], Jbig2TestStream.FirstPage, destination, cancellationToken);
        await Assert.That(destination).IsEquivalentTo(Jbig2RefinementEncoder.ToWhiteOne(Jbig2RefinementEncoder.Parse(OriginalRows), Width));
    }

    /// <summary>Refines into colour output with each template, prediction mode and reference.</summary>
    /// <param name="compact">Whether the compact template is used.</param>
    /// <param name="typical">Whether typical prediction is used.</param>
    /// <param name="mode">How the reference is supplied.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the page is compared.</returns>
    [Test]
    [Arguments(false, true, Jbig2RefinementReference.Intermediate)]
    [Arguments(true, false, Jbig2RefinementReference.LivePage)]
    [Arguments(false, true, Jbig2RefinementReference.LivePage)]
    [Arguments(true, true, Jbig2RefinementReference.Chained)]
    public async Task DecodeColor_Refinement_ReproducesOriginal(bool compact, bool typical, Jbig2RefinementReference mode, CancellationToken cancellationToken)
    {
        var source = Build(compact, typical, mode, SegmentPayloads.ImmediateRefinement);
        var destination = new byte[Width * Height * ImageSize.PixelBytes];
        _ = Jbig2Images.DecodeEmbedded(source, Jbig2TestStream.FirstPage, destination, cancellationToken);
        await Assert.That(destination).IsEquivalentTo(ToColor(Jbig2RefinementEncoder.Parse(OriginalRows)));
    }

    /// <summary>Takes an empty reference for a live-page refinement that lies beyond the page.</summary>
    /// <param name="x">The horizontal offset.</param>
    /// <param name="y">The vertical offset.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the pages are compared.</returns>
    [Test]
    [Arguments(Width, 0)]
    [Arguments(0, Height)]
    public async Task Decode_RefinementBeyondPage_LeavesPageUnchanged(uint x, uint y, CancellationToken cancellationToken)
    {
        var blank = new byte[Width * Height];
        var payload = Jbig2RefinementEncoder.Encode(blank, blank, Width, true, false);
        var source = Jbig2TestStream.Join(
            Page(),
            Jbig2TestStream.Segment(Jbig2TestStream.SecondSegment, SegmentPayloads.ImmediateGeneric, Jbig2TestStream.FirstPage, GenericRegion(Jbig2RefinementEncoder.Parse(ReferenceRows))),
            Jbig2TestStream.Segment(
                Jbig2TestStream.ThirdSegment,
                SegmentPayloads.ImmediateRefinement,
                Jbig2TestStream.FirstPage,
                [.. Jbig2TestStream.Region(Width, Height, x, y, GenericRegions.Replace), CompactFlag, .. payload]));
        var packed = new byte[Height * Stride];
        _ = Jbig2Images.DecodeEmbeddedBilevel(source, [], Jbig2TestStream.FirstPage, packed, cancellationToken);
        var color = new byte[Width * Height * ImageSize.PixelBytes];
        _ = Jbig2Images.DecodeEmbedded(source, Jbig2TestStream.FirstPage, color, cancellationToken);
        var reference = Jbig2RefinementEncoder.Parse(ReferenceRows);
        await Assert.That(packed).IsEquivalentTo(Jbig2RefinementEncoder.ToWhiteOne(reference, Width));
        await Assert.That(color).IsEquivalentTo(ToColor(reference));
    }

    /// <summary>Accepts the lossless refinement segment type.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the page is compared.</returns>
    [Test]
    public async Task Decode_LosslessRefinement_ReproducesOriginal(CancellationToken cancellationToken)
    {
        var source = Build(false, true, Jbig2RefinementReference.Intermediate, SegmentPayloads.LosslessRefinement);
        var destination = new byte[Height * Stride];
        _ = Jbig2Images.DecodeEmbeddedBilevel(source, [], Jbig2TestStream.FirstPage, destination, cancellationToken);
        await Assert.That(destination).IsEquivalentTo(Jbig2RefinementEncoder.ToWhiteOne(Jbig2RefinementEncoder.Parse(OriginalRows), Width));
    }

    /// <summary>Rejects reserved flag bits.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_ReservedFlag_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = Jbig2TestStream.Join(Page(), Refinement(Jbig2TestStream.SecondSegment, SegmentPayloads.ImmediateRefinement, ReservedFlag, DefaultAdaptive, [0x00]));
        await Assert.That(() => Decode(source, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("reserved");
    }

    /// <summary>Rejects adaptive coordinates that are cut short.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_TruncatedAdaptiveOffsets_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = Jbig2TestStream.Join(Page(), Refinement(Jbig2TestStream.SecondSegment, SegmentPayloads.ImmediateRefinement, 0, [0xFF, 0xFF, 0xFF], []));
        await Assert.That(() => Decode(source, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("truncated");
    }

    /// <summary>Rejects adaptive coordinates that point at a pixel that is not decoded yet.</summary>
    /// <param name="x">The horizontal offset.</param>
    /// <param name="y">The vertical offset.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    [Arguments(0, 1)]
    [Arguments(0, 0)]
    [Arguments(1, 0)]
    public async Task Decode_ForwardAdaptiveOffset_ThrowsInvalidData(int x, int y, CancellationToken cancellationToken)
    {
        byte[] adaptive = [(byte)x, (byte)y, 0xFF, 0xFF];
        var source = Jbig2TestStream.Join(Page(), Refinement(Jbig2TestStream.SecondSegment, SegmentPayloads.ImmediateRefinement, 0, adaptive, [0x00]));
        await Assert.That(() => Decode(source, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("not yet decoded");
    }

    /// <summary>Rejects a refinement whose placement differs from its intermediate reference.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_ReferenceWithOtherPlacement_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var reference = Jbig2TestStream.Segment(
            Jbig2TestStream.SecondSegment,
            SegmentPayloads.IntermediateGeneric,
            Jbig2TestStream.FirstPage,
            GenericRegion(Jbig2RefinementEncoder.Parse(ReferenceRows)));
        var refinement = Jbig2TestStream.Segment(
            Jbig2TestStream.ThirdSegment,
            SegmentPayloads.ImmediateRefinement,
            Jbig2TestStream.FirstPage,
            [.. Jbig2TestStream.Region(Width, Height, 1, 0, GenericRegions.Replace), CompactFlag, 0x00, 0x00],
            (byte)Jbig2TestStream.SecondSegment);
        await Assert.That(() => Decode(Jbig2TestStream.Join(Page(), reference, refinement), cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("geometry");
    }

    /// <summary>Converts black-one pixels to opaque red, green, blue and alpha bytes.</summary>
    /// <param name="pixels">The black-one pixels.</param>
    /// <returns>The colour bytes.</returns>
    private static byte[] ToColor(byte[] pixels) =>
        [.. pixels.SelectMany(static pixel => pixel == 1 ? new byte[] { 0, 0, 0, byte.MaxValue } : [byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue])];

    /// <summary>Builds the segments of a refinement scenario.</summary>
    /// <param name="compact">Whether the compact template is used.</param>
    /// <param name="typical">Whether typical prediction is used.</param>
    /// <param name="mode">How the reference is supplied.</param>
    /// <param name="type">The type of the final refinement segment.</param>
    /// <returns>The embedded stream.</returns>
    private static byte[] Build(bool compact, bool typical, Jbig2RefinementReference mode, byte type)
    {
        var reference = Jbig2RefinementEncoder.Parse(ReferenceRows);
        var original = Jbig2RefinementEncoder.Parse(OriginalRows);
        var flags = (byte)((compact ? CompactFlag : 0) | (typical ? TypicalFlag : 0));
        var adaptive = compact ? [] : DefaultAdaptive;
        var payload = Jbig2RefinementEncoder.Encode(original, reference, Width, compact, typical);
        var generic = GenericRegion(reference);
        var final = Refinement(Jbig2TestStream.ThirdSegment, type, flags, adaptive, payload, (byte)Jbig2TestStream.SecondSegment);
        return mode switch
        {
            Jbig2RefinementReference.Intermediate => Jbig2TestStream.Join(
                Page(),
                Jbig2TestStream.Segment(Jbig2TestStream.SecondSegment, SegmentPayloads.IntermediateGeneric, Jbig2TestStream.FirstPage, generic),
                final),
            Jbig2RefinementReference.LivePage => Jbig2TestStream.Join(
                Page(),
                Jbig2TestStream.Segment(Jbig2TestStream.SecondSegment, SegmentPayloads.ImmediateGeneric, Jbig2TestStream.FirstPage, generic),
                Refinement(Jbig2TestStream.ThirdSegment, type, flags, adaptive, payload)),
            _ => Jbig2TestStream.Join(
                Page(),
                Jbig2TestStream.Segment(Jbig2TestStream.SecondSegment, SegmentPayloads.IntermediateGeneric, Jbig2TestStream.FirstPage, generic),
                Jbig2TestStream.Segment(
                    Jbig2TestStream.ThirdSegment,
                    SegmentPayloads.IntermediateRefinement,
                    Jbig2TestStream.FirstPage,
                    [.. Jbig2TestStream.Region(Width, Height, 0, 0, GenericRegions.Replace), flags, .. adaptive, .. Jbig2RefinementEncoder.Encode(reference, reference, Width, compact, typical)],
                    (byte)Jbig2TestStream.SecondSegment),
                Refinement(Jbig2TestStream.FourthSegment, type, flags, adaptive, payload, (byte)Jbig2TestStream.ThirdSegment)),
        };
    }

    /// <summary>Builds the page information segment.</summary>
    /// <returns>The segment bytes.</returns>
    private static byte[] Page() => Jbig2TestStream.Segment(
        Jbig2TestStream.FirstSegment,
        SegmentPayloads.PageInformation,
        Jbig2TestStream.FirstPage,
        Jbig2TestStream.PageInformation(Width, (uint)Height, Jbig2TestStream.OverrideFlag, 0));

    /// <summary>Builds the payload of an arithmetic generic region that holds a bitmap.</summary>
    /// <param name="pixels">The black-one pixels.</param>
    /// <returns>The region payload.</returns>
    private static byte[] GenericRegion(byte[] pixels) => Jbig2RefinementEncoder.GenericRegion(pixels, Width, (0, 0), GenericRegions.Replace);

    /// <summary>Builds a refinement segment over the whole page.</summary>
    /// <param name="number">The segment number.</param>
    /// <param name="type">The segment type.</param>
    /// <param name="flags">The refinement flags.</param>
    /// <param name="adaptive">The adaptive offsets.</param>
    /// <param name="payload">The arithmetic payload.</param>
    /// <param name="references">The referred-to segment numbers.</param>
    /// <returns>The segment bytes.</returns>
    private static byte[] Refinement(uint number, byte type, byte flags, byte[] adaptive, byte[] payload, params byte[] references) => Jbig2TestStream.Segment(
        number,
        type,
        Jbig2TestStream.FirstPage,
        [.. Jbig2TestStream.Region(Width, (uint)Height, 0, 0, GenericRegions.Replace), flags, .. adaptive, .. payload],
        references);

    /// <summary>Decodes a stream into a packed page.</summary>
    /// <param name="source">The stream.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void Decode(byte[] source, CancellationToken cancellationToken) =>
        Jbig2Images.DecodeEmbeddedBilevel(source, [], Jbig2TestStream.FirstPage, new byte[Height * Stride], cancellationToken);
}
