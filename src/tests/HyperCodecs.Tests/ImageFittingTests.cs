// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks sizing content into a box.</summary>
public sealed class ImageFittingTests
{
    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>The side of the square box.</summary>
    private const int BoxSide = 100;

    /// <summary>A quarter of the box side.</summary>
    private const int Quarter = 25;

    /// <summary>Half the box side.</summary>
    private const int HalfSide = 50;

    /// <summary>Twice the box side.</summary>
    private const int Double = 200;

    /// <summary>Four times the box side.</summary>
    private const int Wide = 400;

    /// <summary>The generated placements.</summary>
    private const int Cases = 2_000;

    /// <summary>The largest generated side.</summary>
    private const int LargestSide = 5_000;

    /// <summary>The largest anchor.</summary>
    private const int LastAnchor = (int)ImageAnchor.BottomRight;

    /// <summary>The box.</summary>
    private static readonly ImageSize Box = new(BoxSide, BoxSide);

    /// <summary>A content twice as wide as it is high.</summary>
    private static readonly ImageSize WideContent = new(Wide, Double);

    /// <summary>Gets generated sizes.</summary>
    private static Gen<ImageSize> Sizes { get; } = Gen.Select(Gen.Int[1, LargestSide], Gen.Int[1, LargestSide], static (width, height) => new ImageSize(width, height));

    /// <summary>Checks a wide image contained in a square box sits between bars at the anchor.</summary>
    /// <param name="anchor">The anchor.</param>
    /// <param name="top">The expected top of the image.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ImageAnchor.Center, Quarter)]
    [Arguments(ImageAnchor.TopLeft, 0)]
    [Arguments(ImageAnchor.BottomRight, HalfSide)]
    public async Task Place_ContainWide_LeavesBars(ImageAnchor anchor, int top) =>
        await Assert.That(ImageFitting.Place(WideContent, Box, ImageFit.Contain, anchor))
            .IsEqualTo(new(ImageRectangle.Cover(WideContent), new(0, top, BoxSide, HalfSide)));

    /// <summary>Checks a wide image covering a square box keeps the anchored square of the source.</summary>
    /// <param name="anchor">The anchor.</param>
    /// <param name="left">The expected left edge of the kept part.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ImageAnchor.Center, BoxSide)]
    [Arguments(ImageAnchor.Left, 0)]
    [Arguments(ImageAnchor.Right, Double)]
    public async Task Place_CoverWide_KeepsTheAnchoredSquare(ImageAnchor anchor, int left) =>
        await Assert.That(ImageFitting.Place(WideContent, Box, ImageFit.Cover, anchor))
            .IsEqualTo(new(new(left, 0, Double, Double), ImageRectangle.Cover(Box)));

    /// <summary>Checks stretching uses the whole of both.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Place_Stretch_UsesEverything() =>
        await Assert.That(ImageFitting.Place(WideContent, Box, ImageFit.Stretch, ImageAnchor.Center))
            .IsEqualTo(new(ImageRectangle.Cover(WideContent), ImageRectangle.Cover(Box)));

    /// <summary>Checks that an unknown fit is refused rather than silently stretching or clipping.</summary>
    /// <returns>A task representing the assertion.</returns>
    [Test]
    public async Task Place_UnknownFit_Throws() =>
        await Assert.That(static () => ImageFitting.Place(WideContent, Box, (ImageFit)(-1), ImageAnchor.Center))
            .Throws<ArgumentOutOfRangeException>();

    /// <summary>Checks failed resampling does not return a fitted frame.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task representing the assertion.</returns>
    [Test]
    public async Task ToFrame_UnknownKernel_Throws(CancellationToken cancellationToken)
    {
        const ImageResampleKernel UnknownKernel = (ImageResampleKernel)(-1);
        using var source = ImageFrame.Create(WideContent);
        await Assert.That(() => ImageFitting.ToFrame(source, Box, ImageFit.Contain, ImageAnchor.Center, UnknownKernel, default, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks every generated placement stays inside its content and box and keeps the content's proportions.</summary>
    [Test]
    public void Place_GeneratedSizes_StayInsideAndKeepTheShape() =>
        Gen.Select(Sizes, Sizes, Gen.Int[0, LastAnchor], Gen.Bool, static (content, box, anchor, cover) => new FitCase(content, box, (ImageAnchor)anchor, cover))
            .Sample(KeepsInsideAndShape, seed: "0Tr4mQz8xYw1", iter: Cases, threads: 1);

    /// <summary>Checks a contained fit paints the bars and leaves the image's own colour inside.</summary>
    /// <param name="cancellationToken">Cancels the fit.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ToFrame_Contain_PaintsTheBars(CancellationToken cancellationToken)
    {
        using var source = ImageFrame.Create(WideContent);
        ImageFill.Fill(source, ImageRectangle.Cover(WideContent), new(byte.MaxValue, 0, 0, byte.MaxValue), ImageBlendMode.Source, cancellationToken);
        using var fitted = ImageFitting.ToFrame(source, Box, ImageFit.Contain, ImageAnchor.Center, ImageResampleKernel.Triangle, new(0, 0, byte.MaxValue, byte.MaxValue), cancellationToken);
        var pixels = fitted.Pixels.ToArray();
        await Assert.That(Convert.ToHexString(pixels, 0, PixelBytes)).IsEqualTo("0000FFFF");
        await Assert.That(Convert.ToHexString(pixels, ((HalfSide * BoxSide) + HalfSide) * PixelBytes, PixelBytes)).IsEqualTo("FF0000FF");
        await Assert.That(Convert.ToHexString(pixels, ((BoxSide * BoxSide) - 1) * PixelBytes, PixelBytes)).IsEqualTo("0000FFFF");
    }

    /// <summary>Checks one generated placement stays inside and keeps the shape.</summary>
    /// <param name="fit">The generated placement.</param>
    /// <returns>Whether it does.</returns>
    private static bool KeepsInsideAndShape(FitCase fit)
    {
        var (content, box, anchor, cover) = fit;
        var (source, target) = ImageFitting.Place(content, box, cover ? ImageFit.Cover : ImageFit.Contain, anchor);
        return Inside(source, content) && Inside(target, box) && SameShape(cover ? source : target, cover ? box : content);
    }

    /// <summary>Checks a rectangle lies inside a size.</summary>
    /// <param name="area">The rectangle.</param>
    /// <param name="size">The size.</param>
    /// <returns>Whether it is inside and not empty.</returns>
    private static bool Inside(ImageRectangle area, ImageSize size) =>
        area is { X: >= 0, Y: >= 0, Width: > 0, Height: > 0 } && area.X + area.Width <= size.Width && area.Y + area.Height <= size.Height;

    /// <summary>Checks a rectangle has a size's proportions to within the rounding of one pixel.</summary>
    /// <param name="area">The rectangle.</param>
    /// <param name="shape">The size.</param>
    /// <returns>Whether the proportions match.</returns>
    private static bool SameShape(ImageRectangle area, ImageSize shape)
    {
        // The rounded side may be off by half a pixel, which moves the ratio by at most one pixel of the other side.
        var crossed = Math.Abs(((long)area.Width * shape.Height) - ((long)area.Height * shape.Width));
        return crossed <= Math.Max(shape.Width, shape.Height) || area.Width == 1 || area.Height == 1;
    }

    /// <summary>A generated placement.</summary>
    /// <param name="Content">The content's size.</param>
    /// <param name="Box">The box's size.</param>
    /// <param name="Anchor">The anchor.</param>
    /// <param name="Cover">Whether to cover rather than contain.</param>
    private sealed record FitCase(ImageSize Content, ImageSize Box, ImageAnchor Anchor, bool Cover);
}
