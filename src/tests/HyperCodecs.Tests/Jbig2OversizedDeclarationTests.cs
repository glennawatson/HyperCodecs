// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks that declared sizes far beyond the page are rejected before they drive a decode loop or an allocation.</summary>
public sealed class Jbig2OversizedDeclarationTests
{
    /// <summary>The width and height of the test page.</summary>
    private const int Side = 8;

    /// <summary>The striping field of a page with four-row stripes.</summary>
    private const ushort Striped = 0x8004;

    /// <summary>The page height marker for a height set by the last stripe.</summary>
    private const uint UnknownHeight = uint.MaxValue;

    /// <summary>A width that needs a region of several megapixels.</summary>
    private const uint DamagedWidth = 0x0082_0040;

    /// <summary>The largest signed dimension.</summary>
    private const uint LargestDimension = int.MaxValue;

    /// <summary>The number of symbols one past the dictionary limit.</summary>
    private const uint TooManySymbols = (1U << 20) + 1;

    /// <summary>The side of a symbol that is larger than the symbol limit.</summary>
    private const int HugeSymbolSide = 5_000;

    /// <summary>The header length of a pattern dictionary.</summary>
    private const int PatternHeaderLength = 7;

    /// <summary>The length of a symbol dictionary header with the template 0 adaptive pixels.</summary>
    private const int DictionaryHeaderLength = 18;

    /// <summary>The offset of the total symbol count in that header.</summary>
    private const int TotalOffset = 14;

    /// <summary>The offset of the pattern count in a pattern dictionary header.</summary>
    private const int PatternCountOffset = 3;

    /// <summary>The largest pattern width or height.</summary>
    private const byte LargestPattern = byte.MaxValue;

    /// <summary>The number of grid cells along each side of a grid far larger than its region.</summary>
    private const uint HugeGridSide = 0x0001_0000;

    /// <summary>The length of the halftone grid header.</summary>
    private const int GridHeaderLength = 20;

    /// <summary>The offset of the grid height in the grid header.</summary>
    private const int GridHeightOffset = 4;

    /// <summary>Gets the instance count that no region can hold.</summary>
    private static ReadOnlySpan<byte> HugeInstances => [0x7F, 0xFF, 0xFF, 0xFF];

    /// <summary>Rejects a generic region larger than a page of known height.</summary>
    /// <param name="width">The declared width.</param>
    /// <param name="height">The declared height.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the region is rejected.</returns>
    [Test]
    [Arguments(Side + 1U, (uint)Side)]
    [Arguments((uint)Side, Side + 1U)]
    [Arguments(DamagedWidth, (uint)Side)]
    [Arguments((uint)Side, LargestDimension)]
    public async Task Decode_GenericRegionLargerThanPage_ThrowsInvalidData(uint width, uint height, CancellationToken cancellationToken)
    {
        var source = Jbig2TestStream.Join(
            Page(Side, 0),
            Jbig2TestStream.Segment(Jbig2TestStream.SecondSegment, SegmentPayloads.ImmediateGeneric, Jbig2TestStream.FirstPage, Jbig2TestStream.GenericRegion(width, height, 0, 0, 0)));
        await AssertRejected(source, cancellationToken);
    }

    /// <summary>Rejects a generic region taller than the stripe of a page whose height is not yet known.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the region is rejected.</returns>
    [Test]
    public async Task Decode_GenericRegionTallerThanStripe_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = Jbig2TestStream.Join(
            Page(UnknownHeight, Striped),
            Jbig2TestStream.Segment(Jbig2TestStream.SecondSegment, SegmentPayloads.ImmediateGeneric, Jbig2TestStream.FirstPage, Jbig2TestStream.GenericRegion(Side, LargestDimension, 0, 0, 0)));
        await AssertRejected(source, cancellationToken);
    }

    /// <summary>Rejects a text region that declares more instances than its area can hold.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the region is rejected.</returns>
    [Test]
    public async Task Decode_TextRegionWithHugeInstanceCount_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        byte[] payload = [.. Jbig2TestStream.Region(Side, Side, 0, 0, 0), 0x00, 0x00, .. HugeInstances];
        var source = Jbig2TestStream.Join(
            Page(Side, 0),
            Jbig2TestStream.Segment(Jbig2TestStream.SecondSegment, SegmentPayloads.ImmediateText, Jbig2TestStream.FirstPage, payload));
        await AssertRejected(source, cancellationToken);
    }

    /// <summary>Rejects a symbol dictionary that declares more symbols than the limit.</summary>
    /// <returns>A task that completes after the header is rejected.</returns>
    [Test]
    public async Task Read_DictionaryWithTooManySymbols_ThrowsInvalidData()
    {
        var header = new byte[DictionaryHeaderLength];
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(TotalOffset), TooManySymbols);
        await Assert.That(() => DictionaryHeader.Read(header, 0)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a symbol bitmap larger than the symbol limit.</summary>
    /// <returns>A task that completes after the bitmap is rejected.</returns>
    [Test]
    public async Task Rent_HugeSymbol_ThrowsInvalidData() =>
        await Assert.That(static () => SymbolBitmap.Rent(new(HugeSymbolSide, HugeSymbolSide))).Throws<InvalidDataException>();

    /// <summary>Rejects a pattern dictionary whose collective bitmap is larger than the pattern limit.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the dictionary is rejected.</returns>
    [Test]
    public async Task Decode_HugePatternDictionary_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var header = new byte[PatternHeaderLength];
        header[1] = LargestPattern;
        header[2] = LargestPattern;
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(PatternCountOffset), ushort.MaxValue);
        await Assert.That(() => PatternDictionaries.Decode(header, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a halftone grid with far more cells than its region has pixels.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the grid is rejected.</returns>
    [Test]
    public async Task Decode_HugeHalftoneGrid_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var grid = new byte[GridHeaderLength];
        BinaryPrimitives.WriteUInt32BigEndian(grid, HugeGridSide);
        BinaryPrimitives.WriteUInt32BigEndian(grid.AsSpan(GridHeightOffset), HugeGridSide);
        byte[] payload = [.. Jbig2TestStream.Region(Side, Side, 0, 0, 0), 0x00, .. grid];
        var page = new PageInformation(new(Side, Side), false, 0, true, 0);
        await Assert.That(() => HalftoneRegions.Decode(payload, page, default, Jbig2PdfReadMode.Strict, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Builds a page information segment.</summary>
    /// <param name="height">The page height.</param>
    /// <param name="striping">The striping field.</param>
    /// <returns>The segment bytes.</returns>
    private static byte[] Page(uint height, ushort striping) => Jbig2TestStream.Segment(
        Jbig2TestStream.FirstSegment,
        SegmentPayloads.PageInformation,
        Jbig2TestStream.FirstPage,
        Jbig2TestStream.PageInformation(Side, height, 0, striping));

    /// <summary>Checks that an embedded stream is rejected without touching the destination.</summary>
    /// <param name="source">The embedded stream.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    private static async Task AssertRejected(byte[] source, CancellationToken cancellationToken)
    {
        var destination = new byte[Side * Side * ImageSize.PixelBytes];
        await Assert.That(() => Jbig2Images.DecodeEmbedded(source, Jbig2TestStream.FirstPage, destination, cancellationToken)).Throws<InvalidDataException>();
    }
}
