// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks changing the canvas around an image and laying it over a colour.</summary>
public sealed class ImageCanvasTests
{
    /// <summary>Opaque red.</summary>
    private const string Red = "FF0000FF";

    /// <summary>Opaque blue.</summary>
    private const string Blue = "0000FFFF";

    /// <summary>A fully clear pixel.</summary>
    private const string Clear = "00000000";

    /// <summary>The side of a small frame.</summary>
    private const int Small = 2;

    /// <summary>The side of a large frame.</summary>
    private const int Large = 4;

    /// <summary>The blue background.</summary>
    private static readonly ImageColor BlueColor = new(0, 0, byte.MaxValue, byte.MaxValue);

    /// <summary>Checks the resize does not return a frame when the source was disposed.</summary>
    /// <param name="cancellationToken">Cancels the resize.</param>
    /// <returns>A task representing the assertion.</returns>
    [Test]
    public async Task Resize_DisposedSource_Throws(CancellationToken cancellationToken)
    {
        var source = ImageFrame.Create(new(1, 1));
        source.Dispose();
        await Assert.That(() => ImageCanvas.Resize(source, new(Large, Large), ImageAnchor.Center, BlueColor, cancellationToken))
            .Throws<ObjectDisposedException>();
    }

    /// <summary>Checks growing the canvas centres the image in background.</summary>
    /// <param name="cancellationToken">Cancels the resize.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Resize_Grow_CentresTheImage(CancellationToken cancellationToken)
    {
        using var source = Solid(Small, new(byte.MaxValue, 0, 0, byte.MaxValue), cancellationToken);
        using var grown = ImageCanvas.Resize(source, new(Large, Large), ImageAnchor.Center, BlueColor, cancellationToken);
        await Assert.That(Row(grown, 0)).IsEqualTo(Blue + Blue + Blue + Blue);
        await Assert.That(Row(grown, 1)).IsEqualTo(Blue + Red + Red + Blue);
        await Assert.That(Row(grown, Large - 1)).IsEqualTo(Blue + Blue + Blue + Blue);
    }

    /// <summary>Checks shrinking the canvas keeps the anchored part.</summary>
    /// <param name="cancellationToken">Cancels the resize.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Resize_ShrinkToBottomRight_KeepsThatCorner(CancellationToken cancellationToken)
    {
        using var source = ImageFrame.Create(new(Large, Large));
        ImageFill.Fill(source, new(Small, Small, Small, Small), new(byte.MaxValue, 0, 0, byte.MaxValue), ImageBlendMode.Source, cancellationToken);
        using var shrunk = ImageCanvas.Resize(source, new(Small, Small), ImageAnchor.BottomRight, BlueColor, cancellationToken);
        await Assert.That(Row(shrunk, 0) + Row(shrunk, 1)).IsEqualTo(Red + Red + Red + Red);
    }

    /// <summary>Checks padding adds background on each side, and a negative thickness cuts.</summary>
    /// <param name="cancellationToken">Cancels the padding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Pad_MixedThickness_AddsAndCuts(CancellationToken cancellationToken)
    {
        using var source = Solid(Small, new(byte.MaxValue, 0, 0, byte.MaxValue), cancellationToken);
        using var padded = ImageCanvas.Pad(source, new(1, -1, 0, 1), BlueColor, cancellationToken);
        await Assert.That(padded.Size).IsEqualTo(new(Small + 1, Small));
        await Assert.That(Row(padded, 0)).IsEqualTo(Blue + Red + Red);
        await Assert.That(Row(padded, 1)).IsEqualTo(Blue + Blue + Blue);
    }

    /// <summary>Checks padding that removes everything throws.</summary>
    /// <param name="cancellationToken">Cancels the padding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Pad_RemovesEverything_Throws(CancellationToken cancellationToken)
    {
        using var source = ImageFrame.Create(new(Small, Small));
        await Assert.That(() => ImageCanvas.Pad(source, ImageThickness.Uniform(-1), BlueColor, cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks flattening fills clear pixels with the background and blends half-clear ones, across the vector and tail paths.</summary>
    /// <param name="cancellationToken">Cancels the flatten.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Flatten_ClearAndHalf_BlendWithTheBackground(CancellationToken cancellationToken)
    {
        const int Width = 11;
        using var frame = ImageFrame.Create(new(Width, 1));
        ImageFill.Fill(frame, new(Width - 1, 0, 1, 1), new(byte.MaxValue, 0, 0, 0x80), ImageBlendMode.Source, cancellationToken);
        ImageFill.Fill(frame, new(1, 0, 1, 1), new(byte.MaxValue, 0, 0, 0x80), ImageBlendMode.Source, cancellationToken);
        ImageCanvas.Flatten(frame, BlueColor, cancellationToken);
        var row = Row(frame, 0);
        await Assert.That(row[..Red.Length]).IsEqualTo(Blue);
        await Assert.That(row.Substring(Red.Length, Red.Length)).IsEqualTo("80007FFF");
        await Assert.That(row[^Red.Length..]).IsEqualTo("80007FFF");
    }

    /// <summary>Checks a clear background leaves the frame alone.</summary>
    /// <param name="cancellationToken">Cancels the flatten.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Flatten_ClearBackground_ChangesNothing(CancellationToken cancellationToken)
    {
        using var frame = ImageFrame.Create(new(Small, 1));
        ImageCanvas.Flatten(frame, default, cancellationToken);
        await Assert.That(Row(frame, 0)).IsEqualTo(Clear + Clear);
    }

    /// <summary>Makes a square frame of one colour.</summary>
    /// <param name="side">The side.</param>
    /// <param name="color">The colour.</param>
    /// <param name="cancellationToken">Cancels the fill.</param>
    /// <returns>The frame.</returns>
    private static ImageFrame Solid(int side, ImageColor color, CancellationToken cancellationToken)
    {
        var frame = ImageFrame.Create(new(side, side));
        ImageFill.Fill(frame, ImageRectangle.Cover(frame.Size), color, ImageBlendMode.Source, cancellationToken);
        return frame;
    }

    /// <summary>Gets one row as hex.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="row">The row.</param>
    /// <returns>The hex.</returns>
    private static string Row(ImageFrame frame, int row) => Convert.ToHexString(frame.GetArea(new(0, row, frame.Size.Width, 1)).Pixels);
}
