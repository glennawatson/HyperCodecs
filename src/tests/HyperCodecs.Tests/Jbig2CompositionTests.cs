// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks how generic regions combine with the page and with each other, in packed and in colour output.</summary>
public sealed class Jbig2CompositionTests
{
    /// <summary>The page width.</summary>
    private const int Width = 10;

    /// <summary>The page height.</summary>
    private const int Height = 4;

    /// <summary>The combination operator that keeps pixels set in both bitmaps.</summary>
    private const byte And = 1;

    /// <summary>The combination operator that keeps pixels set in exactly one bitmap.</summary>
    private const byte ExclusiveOr = 2;

    /// <summary>The combination operator that keeps pixels that match in both bitmaps.</summary>
    private const byte ExclusiveNor = 3;

    /// <summary>The first picture, drawn onto the page.</summary>
    private static readonly string[] FirstRows = ["##########", "#####.....", ".....#####", "#.#.#.#.#."];

    /// <summary>The second picture, combined with the first.</summary>
    private static readonly string[] SecondRows = ["#.#.#.#.#.", "##..##..##", "##########", ".........."];

    /// <summary>Gets the number of bytes in one packed page row.</summary>
    private static int Stride => BilevelBitmap.GetStride(Width);

    /// <summary>Combines a second region with a first one using every operator, in packed output.</summary>
    /// <param name="combination">The combination operator.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the page is compared.</returns>
    [Test]
    [Arguments((byte)0)]
    [Arguments(And)]
    [Arguments(ExclusiveOr)]
    [Arguments(ExclusiveNor)]
    [Arguments(GenericRegions.Replace)]
    public async Task Decode_CombinedRegions_PackedMatchesOperator(byte combination, CancellationToken cancellationToken)
    {
        var destination = new byte[Height * Stride];
        _ = Jbig2Images.DecodeEmbeddedBilevel(Build(combination, (0, 0)), [], Jbig2TestStream.FirstPage, destination, cancellationToken);
        await Assert.That(destination).IsEquivalentTo(Jbig2RefinementEncoder.ToWhiteOne(Expected(combination), Width));
    }

    /// <summary>Combines a second region with a first one using every operator, in colour output.</summary>
    /// <param name="combination">The combination operator.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the page is compared.</returns>
    [Test]
    [Arguments((byte)0)]
    [Arguments(And)]
    [Arguments(ExclusiveOr)]
    [Arguments(ExclusiveNor)]
    [Arguments(GenericRegions.Replace)]
    public async Task Decode_CombinedRegions_ColorMatchesOperator(byte combination, CancellationToken cancellationToken)
    {
        var destination = new byte[Width * Height * ImageSize.PixelBytes];
        _ = Jbig2Images.DecodeEmbedded(Build(combination, (0, 0)), Jbig2TestStream.FirstPage, destination, cancellationToken);
        await Assert.That(destination).IsEquivalentTo(ToColor(Expected(combination)));
    }

    /// <summary>Ignores a region that lies wholly below or to the right of the page.</summary>
    /// <param name="x">The horizontal offset.</param>
    /// <param name="y">The vertical offset.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the page is compared.</returns>
    [Test]
    [Arguments(Width, 0)]
    [Arguments(0, Height)]
    public async Task Decode_RegionBeyondPage_LeavesPageUnchanged(uint x, uint y, CancellationToken cancellationToken)
    {
        var packed = new byte[Height * Stride];
        _ = Jbig2Images.DecodeEmbeddedBilevel(Build(GenericRegions.Replace, (x, y)), [], Jbig2TestStream.FirstPage, packed, cancellationToken);
        var color = new byte[Width * Height * ImageSize.PixelBytes];
        _ = Jbig2Images.DecodeEmbedded(Build(GenericRegions.Replace, (x, y)), Jbig2TestStream.FirstPage, color, cancellationToken);
        var first = Jbig2RefinementEncoder.Parse(FirstRows);
        await Assert.That(packed).IsEquivalentTo(Jbig2RefinementEncoder.ToWhiteOne(first, Width));
        await Assert.That(color).IsEquivalentTo(ToColor(first));
    }

    /// <summary>Builds a page with the first picture and a second picture combined over it.</summary>
    /// <param name="combination">The operator of the second region.</param>
    /// <param name="position">The position of the second region.</param>
    /// <returns>The embedded stream.</returns>
    private static byte[] Build(byte combination, (uint X, uint Y) position) => Jbig2TestStream.Join(
        Jbig2TestStream.Segment(
            Jbig2TestStream.FirstSegment,
            SegmentPayloads.PageInformation,
            Jbig2TestStream.FirstPage,
            Jbig2TestStream.PageInformation(Width, Height, Jbig2TestStream.OverrideFlag, 0)),
        Jbig2TestStream.Segment(
            Jbig2TestStream.SecondSegment,
            SegmentPayloads.ImmediateGeneric,
            Jbig2TestStream.FirstPage,
            Jbig2RefinementEncoder.GenericRegion(Jbig2RefinementEncoder.Parse(FirstRows), Width, (0, 0), GenericRegions.Replace)),
        Jbig2TestStream.Segment(
            Jbig2TestStream.ThirdSegment,
            SegmentPayloads.ImmediateGeneric,
            Jbig2TestStream.FirstPage,
            Jbig2RefinementEncoder.GenericRegion(Jbig2RefinementEncoder.Parse(SecondRows), Width, position, combination)));

    /// <summary>Combines the two pictures with an operator.</summary>
    /// <param name="combination">The operator.</param>
    /// <returns>The black-one pixels.</returns>
    private static byte[] Expected(byte combination)
    {
        var first = Jbig2RefinementEncoder.Parse(FirstRows);
        var second = Jbig2RefinementEncoder.Parse(SecondRows);
        return [.. first.Zip(second, (previous, incoming) => (byte)(combination switch
        {
            0 => previous | incoming,
            And => previous & incoming,
            ExclusiveOr => previous ^ incoming,
            ExclusiveNor => 1 - (previous ^ incoming),
            _ => incoming,
        }))];
    }

    /// <summary>Converts black-one pixels to opaque red, green, blue and alpha bytes.</summary>
    /// <param name="pixels">The black-one pixels.</param>
    /// <returns>The colour bytes.</returns>
    private static byte[] ToColor(byte[] pixels) =>
        [.. pixels.SelectMany(static pixel => pixel == 1 ? new byte[] { 0, 0, 0, byte.MaxValue } : [byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue])];
}
