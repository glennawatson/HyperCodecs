// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks viewing and cropping areas of a frame.</summary>
public sealed class ImageFrameAreaTests
{
    /// <summary>The side of the test frame.</summary>
    private const int Side = 4;

    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>The side of the inner area.</summary>
    private const int Inner = 2;

    /// <summary>The index of the pixel at column 1, row 1.</summary>
    private const byte FirstInner = 5;

    /// <summary>The index of the pixel at column 2, row 1.</summary>
    private const byte SecondInner = 6;

    /// <summary>The index of the pixel at column 1, row 2.</summary>
    private const byte BelowInner = 9;

    /// <summary>Checks a view sees the frame's own pixels, with the frame's row pitch.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetArea_InnerSquare_SeesTheFramePixels()
    {
        using var frame = Numbered();
        var area = frame.GetArea(new(1, 1, Inner, Inner));
        var layout = area.Layout;
        var first = area.GetRow(0)[0];
        var second = area.GetRow(1)[0];
        await Assert.That(layout).IsEqualTo(new(new(Inner, Inner), Side * PixelBytes));
        await Assert.That(first).IsEqualTo(FirstInner);
        await Assert.That(second).IsEqualTo(BelowInner);
    }

    /// <summary>Checks an operation on a view changes only the view's pixels.</summary>
    /// <param name="cancellationToken">Cancels the fill.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetArea_FilledView_ChangesOnlyTheArea(CancellationToken cancellationToken)
    {
        using var frame = ImageFrame.Create(new(Side, Side));
        var area = frame.GetArea(new(1, 1, Inner, Inner));
        ImageFill.Fill(area.Pixels, area.Layout, ImageRectangle.Cover(area.Size), new(byte.MaxValue, 0, 0, byte.MaxValue), ImageBlendMode.Source, cancellationToken);
        var pixels = frame.Pixels.ToArray();
        await Assert.That(Alpha(pixels, 0, 0)).IsEqualTo((byte)0);
        await Assert.That(Alpha(pixels, 1, 1)).IsEqualTo(byte.MaxValue);
        await Assert.That(Alpha(pixels, Inner, Inner)).IsEqualTo(byte.MaxValue);
        await Assert.That(Alpha(pixels, Inner + 1, Inner)).IsEqualTo((byte)0);
        await Assert.That(Alpha(pixels, 1, Inner + 1)).IsEqualTo((byte)0);
    }

    /// <summary>Checks a rectangle off the corner is clipped, and one off the frame gives an empty view.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetArea_OffTheEdges_IsClippedOrEmpty()
    {
        using var frame = Numbered();
        var clipped = frame.GetArea(new(-1, Side - 1, Side, Side)).Size;
        var missed = frame.GetArea(new(Side, 0, 1, 1)).Pixels.IsEmpty;
        await Assert.That(clipped).IsEqualTo(new(Side - 1, 1));
        await Assert.That(missed).IsTrue();
    }

    /// <summary>Checks a crop copies the area's pixels into a packed frame.</summary>
    /// <param name="cancellationToken">Cancels the crop.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Crop_InnerSquare_CopiesTheArea(CancellationToken cancellationToken)
    {
        using var frame = Numbered();
        using var cropped = frame.Crop(new(1, 1, Inner, Inner), cancellationToken);
        var pixels = cropped.Pixels.ToArray();
        await Assert.That(cropped.Size).IsEqualTo(new(Inner, Inner));
        await Assert.That(pixels[0]).IsEqualTo(FirstInner);
        await Assert.That(pixels[PixelBytes]).IsEqualTo(SecondInner);
        await Assert.That(pixels[Inner * PixelBytes]).IsEqualTo(BelowInner);
    }

    /// <summary>Checks cropping outside the frame throws.</summary>
    /// <param name="cancellationToken">Cancels the crop.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Crop_OutsideTheFrame_Throws(CancellationToken cancellationToken)
    {
        using var frame = Numbered();
        await Assert.That(() => frame.Crop(new(Side, Side, 1, 1), cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Makes a frame whose pixels each hold their own index in red and are opaque.</summary>
    /// <returns>The frame.</returns>
    private static ImageFrame Numbered()
    {
        var frame = ImageFrame.Create(new(Side, Side));
        var pixels = frame.Pixels;
        for (var pixel = 0; pixel < Side * Side; pixel++)
        {
            pixels[pixel * PixelBytes] = (byte)pixel;
            pixels[(pixel * PixelBytes) + PixelBytes - 1] = byte.MaxValue;
        }

        return frame;
    }

    /// <summary>Reads one pixel's alpha from a packed square.</summary>
    /// <param name="pixels">The pixels.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The alpha.</returns>
    private static byte Alpha(byte[] pixels, int x, int y) => pixels[(((y * Side) + x) * PixelBytes) + PixelBytes - 1];
}
