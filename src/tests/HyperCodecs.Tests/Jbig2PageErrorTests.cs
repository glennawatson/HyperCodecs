// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks page, stripe, extension and intermediate region validation in embedded JBIG2 streams.</summary>
public sealed class Jbig2PageErrorTests
{
    /// <summary>The width and height of the test page.</summary>
    private const int Side = 8;

    /// <summary>The page height marker for a height set by the last stripe.</summary>
    private const uint UnknownHeight = uint.MaxValue;

    /// <summary>The striping field of a page with four-row stripes.</summary>
    private const ushort Striped = 0x8004;

    /// <summary>The stripe end row that lies beyond the page.</summary>
    private const uint BeyondPage = 20;

    /// <summary>The segment number of a refined segment that does not exist.</summary>
    private const byte MissingNumber = 7;

    /// <summary>The segment type that no decoder assigns a meaning to.</summary>
    private const byte ReservedType = 12;

    /// <summary>The segment type of a reserved dictionary-range segment.</summary>
    private const byte ReservedDictionaryType = 1;

    /// <summary>The refinement flags byte that selects the compact template.</summary>
    private const byte CompactTemplate = 0x01;

    /// <summary>The number of white pixels in the page.</summary>
    private const int Pixels = Side * Side;

    /// <summary>Gets the dimensions of the test page.</summary>
    private static ImageSize Page => new(Side, Side);

    /// <summary>Gets an optional extension payload.</summary>
    private static ReadOnlySpan<byte> OptionalExtension => [0x00, 0x00, 0x00, 0x01];

    /// <summary>Gets a required extension payload.</summary>
    private static ReadOnlySpan<byte> RequiredExtensionData => [0x80, 0x00, 0x00, 0x00];

    /// <summary>Rejects each malformed embedded page.</summary>
    /// <param name="scenario">The malformed layout.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    [Arguments(Jbig2PageErrorScenario.SegmentAfterEnd)]
    [Arguments(Jbig2PageErrorScenario.DuplicatePage)]
    [Arguments(Jbig2PageErrorScenario.MissingPageInformation)]
    [Arguments(Jbig2PageErrorScenario.PageInformationLength)]
    [Arguments(Jbig2PageErrorScenario.ZeroWidth)]
    [Arguments(Jbig2PageErrorScenario.StripeWithoutStriping)]
    [Arguments(Jbig2PageErrorScenario.StripeBeyondPage)]
    [Arguments(Jbig2PageErrorScenario.StripeLength)]
    [Arguments(Jbig2PageErrorScenario.UnknownHeightWithoutStripe)]
    [Arguments(Jbig2PageErrorScenario.ShortExtension)]
    [Arguments(Jbig2PageErrorScenario.RefinementReferences)]
    [Arguments(Jbig2PageErrorScenario.IntermediateWithoutReference)]
    [Arguments(Jbig2PageErrorScenario.MissingIntermediate)]
    [Arguments(Jbig2PageErrorScenario.DuplicateIntermediate)]
    [Arguments(Jbig2PageErrorScenario.UnusedIntermediate)]
    public async Task Decode_InvalidPage_ThrowsInvalidData(Jbig2PageErrorScenario scenario, CancellationToken cancellationToken)
    {
        var source = Build(scenario);
        var destination = new byte[Pixels * ImageSize.PixelBytes];
        await Assert.That(() => Jbig2Images.DecodeEmbedded(source, Jbig2TestStream.FirstPage, destination, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects segments that a decoder cannot use for the page.</summary>
    /// <param name="scenario">The unsupported layout.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    [Arguments(Jbig2PageErrorScenario.RequiredExtension)]
    [Arguments(Jbig2PageErrorScenario.ReservedPageSegment)]
    public async Task Decode_UnsupportedSegment_ThrowsNotSupported(Jbig2PageErrorScenario scenario, CancellationToken cancellationToken)
    {
        var source = Build(scenario);
        var destination = new byte[Pixels * ImageSize.PixelBytes];
        await Assert.That(() => Jbig2Images.DecodeEmbedded(source, Jbig2TestStream.FirstPage, destination, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects a page number that is absent from the stream.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task that completes after the page is rejected.</returns>
    [Test]
    public async Task GetEmbeddedSize_AbsentPage_ThrowsArgumentOutOfRange(CancellationToken cancellationToken)
    {
        var source = Jbig2TestStream.Segment(Jbig2TestStream.FirstSegment, SegmentPayloads.PageInformation, Jbig2TestStream.FirstPage, Jbig2TestStream.PageInformation(Side, Side, 0, 0));
        await Assert.That(() => Jbig2Images.GetEmbeddedSize(source, Jbig2TestStream.FirstPage + 1, cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Ignores an optional extension in the page stream and in the globals stream.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the page is decoded.</returns>
    [Test]
    public async Task Decode_OptionalExtension_IsIgnored(CancellationToken cancellationToken)
    {
        var source = Jbig2TestStream.Join(PageInformation(), Extension(Jbig2TestStream.SecondSegment, OptionalExtension.ToArray()));
        var globals = Extension(Jbig2TestStream.FirstSegment, OptionalExtension.ToArray());
        var destination = new byte[Side];
        var size = Jbig2Images.DecodeEmbeddedBilevel(source, globals, Jbig2TestStream.FirstPage, destination, cancellationToken);
        await Assert.That(size).IsEqualTo(Page);
    }

    /// <summary>Ignores a reserved dictionary-range segment that is not tied to a page.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the page is decoded.</returns>
    [Test]
    public async Task Decode_UnassociatedReservedSegment_IsIgnored(CancellationToken cancellationToken)
    {
        var reserved = Jbig2TestStream.Segment(Jbig2TestStream.SecondSegment, ReservedDictionaryType, 0, []);
        var source = Jbig2TestStream.Join(PageInformation(), reserved);
        var destination = new byte[Pixels * ImageSize.PixelBytes];
        await Assert.That(Jbig2Images.DecodeEmbedded(source, Jbig2TestStream.FirstPage, destination, cancellationToken)).IsEqualTo(Page);
    }

    /// <summary>Rejects a required extension in the shared stream.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_RequiredGlobalExtension_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var globals = Extension(Jbig2TestStream.FirstSegment, RequiredExtensionData.ToArray());
        var destination = new byte[Side];
        await Assert.That(() => Jbig2Images.DecodeEmbeddedBilevel(PageInformation(), globals, Jbig2TestStream.FirstPage, destination, cancellationToken))
            .Throws<NotSupportedException>();
    }

    /// <summary>Builds an extension segment with no page association.</summary>
    /// <param name="number">The segment number.</param>
    /// <param name="data">The extension payload.</param>
    /// <returns>The segment bytes.</returns>
    private static byte[] Extension(uint number, byte[] data) => Jbig2TestStream.Segment(number, SegmentPayloads.Extension, 0, data);

    /// <summary>Builds a segment on the test page.</summary>
    /// <param name="number">The segment number.</param>
    /// <param name="type">The segment type.</param>
    /// <param name="data">The payload.</param>
    /// <returns>The segment bytes.</returns>
    private static byte[] OnPage(uint number, byte type, byte[] data) => Jbig2TestStream.Segment(number, type, Jbig2TestStream.FirstPage, data);

    /// <summary>Builds the page information segment of the test page.</summary>
    /// <returns>The segment bytes.</returns>
    private static byte[] PageInformation() => Jbig2TestStream.Segment(
        Jbig2TestStream.FirstSegment,
        SegmentPayloads.PageInformation,
        Jbig2TestStream.FirstPage,
        Jbig2TestStream.PageInformation(Side, Side, 0, 0));

    /// <summary>Builds a refinement segment with a compact template and arbitrary arithmetic data.</summary>
    /// <param name="number">The segment number.</param>
    /// <param name="type">The segment type.</param>
    /// <param name="references">The referred-to segment numbers.</param>
    /// <returns>The segment bytes.</returns>
    private static byte[] Refinement(uint number, byte type, params byte[] references) => Jbig2TestStream.Segment(
        number,
        type,
        Jbig2TestStream.FirstPage,
        [.. Jbig2TestStream.Region(Side, Side, 0, 0, GenericRegions.Replace), CompactTemplate, 0x00, 0x00],
        references);

    /// <summary>Builds an intermediate generic region.</summary>
    /// <param name="number">The segment number.</param>
    /// <returns>The segment bytes.</returns>
    private static byte[] Intermediate(uint number) => Jbig2TestStream.Segment(
        number,
        SegmentPayloads.IntermediateGeneric,
        Jbig2TestStream.FirstPage,
        Jbig2TestStream.GenericRegion(Side, Side, 0, 0, 0));

    /// <summary>Builds the stream for a scenario.</summary>
    /// <param name="scenario">The layout.</param>
    /// <returns>The stream.</returns>
    private static byte[] Build(Jbig2PageErrorScenario scenario)
    {
        var page = PageInformation();
        var end = Jbig2TestStream.EndOfPage(Jbig2TestStream.SecondSegment);
        return scenario switch
        {
            Jbig2PageErrorScenario.SegmentAfterEnd => Jbig2TestStream.Join(page, end, Jbig2TestStream.EndOfPage(Jbig2TestStream.ThirdSegment)),
            Jbig2PageErrorScenario.DuplicatePage => Jbig2TestStream.Join(
                page,
                Jbig2TestStream.Segment(Jbig2TestStream.SecondSegment, SegmentPayloads.PageInformation, Jbig2TestStream.FirstPage, Jbig2TestStream.PageInformation(Side, Side, 0, 0))),
            Jbig2PageErrorScenario.MissingPageInformation => Jbig2TestStream.EndOfPage(Jbig2TestStream.FirstSegment),
            Jbig2PageErrorScenario.PageInformationLength => OnPage(Jbig2TestStream.FirstSegment, SegmentPayloads.PageInformation, new byte[Jbig2TestStream.PageInformationLength - 1]),
            Jbig2PageErrorScenario.ZeroWidth => OnPage(Jbig2TestStream.FirstSegment, SegmentPayloads.PageInformation, Jbig2TestStream.PageInformation(0, Side, 0, 0)),
            Jbig2PageErrorScenario.StripeWithoutStriping => Jbig2TestStream.Join(page, Jbig2TestStream.EndOfStripe(Jbig2TestStream.SecondSegment, 0)),
            Jbig2PageErrorScenario.StripeBeyondPage => Jbig2TestStream.Join(Striped8(Side), Jbig2TestStream.EndOfStripe(Jbig2TestStream.SecondSegment, BeyondPage)),
            Jbig2PageErrorScenario.StripeLength => Jbig2TestStream.Join(
                Striped8(Side),
                Jbig2TestStream.Segment(Jbig2TestStream.SecondSegment, SegmentPayloads.EndOfStripe, Jbig2TestStream.FirstPage, [0x00])),
            Jbig2PageErrorScenario.UnknownHeightWithoutStripe => Striped8(UnknownHeight),
            Jbig2PageErrorScenario.ShortExtension => Jbig2TestStream.Join(page, Extension(Jbig2TestStream.SecondSegment, [0x00, 0x00])),
            Jbig2PageErrorScenario.RequiredExtension => Jbig2TestStream.Join(page, Extension(Jbig2TestStream.SecondSegment, RequiredExtensionData.ToArray())),
            Jbig2PageErrorScenario.ReservedPageSegment => Jbig2TestStream.Join(page, Jbig2TestStream.Segment(Jbig2TestStream.SecondSegment, ReservedType, Jbig2TestStream.FirstPage, [])),
            Jbig2PageErrorScenario.RefinementReferences => Jbig2TestStream.Join(
                page,
                Intermediate(Jbig2TestStream.SecondSegment),
                Intermediate(Jbig2TestStream.ThirdSegment),
                Refinement(Jbig2TestStream.FourthSegment, SegmentPayloads.ImmediateRefinement, (byte)Jbig2TestStream.SecondSegment, (byte)Jbig2TestStream.ThirdSegment)),
            Jbig2PageErrorScenario.IntermediateWithoutReference => Jbig2TestStream.Join(page, Refinement(Jbig2TestStream.SecondSegment, SegmentPayloads.IntermediateRefinement)),
            Jbig2PageErrorScenario.MissingIntermediate => Jbig2TestStream.Join(page, Refinement(Jbig2TestStream.FourthSegment + MissingNumber, SegmentPayloads.ImmediateRefinement, MissingNumber)),
            Jbig2PageErrorScenario.DuplicateIntermediate => Jbig2TestStream.Join(page, Intermediate(Jbig2TestStream.SecondSegment), Intermediate(Jbig2TestStream.SecondSegment)),
            _ => Jbig2TestStream.Join(page, Intermediate(Jbig2TestStream.SecondSegment)),
        };
    }

    /// <summary>Builds a striped page information segment.</summary>
    /// <param name="height">The page height.</param>
    /// <returns>The segment bytes.</returns>
    private static byte[] Striped8(uint height) => Jbig2TestStream.Segment(
        Jbig2TestStream.FirstSegment,
        SegmentPayloads.PageInformation,
        Jbig2TestStream.FirstPage,
        Jbig2TestStream.PageInformation(Side, height, 0, Striped));
}
