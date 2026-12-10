// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks blurring and sharpening premultiplied images in place.</summary>
public sealed class ImageBlurTests
{
    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>A deviation of one pixel.</summary>
    private const float OnePixel = 1;

    /// <summary>A deviation past the limit.</summary>
    private const float TooWide = 257;

    /// <summary>An amount past the limit.</summary>
    private const float TooStrong = 17;

    /// <summary>An in-place operation on a buffer.</summary>
    /// <param name="pixels">The pixels.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    private delegate void RowOperation(Span<byte> pixels, ImageBufferLayout layout, CancellationToken cancellationToken);

    /// <summary>Checks a box blur with a reach of one averages each pixel with the neighbours inside the row.</summary>
    /// <param name="cancellationToken">Cancels the blur.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Box_ReachOne_AveragesNeighboursInside(CancellationToken cancellationToken) =>
        await Assert.That(BlurRow("000000FF5A5A5AFF000000FF", static (pixels, layout, token) => ImageBlur.Box(pixels, layout, 1, token), cancellationToken))
            .IsEqualTo("2D2D2DFF1E1E1EFF2D2D2DFF");

    /// <summary>Checks an unsharp mask pushes both sides of an edge apart.</summary>
    /// <param name="cancellationToken">Cancels the sharpening.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Unsharp_Edge_PushesBothSidesApart(CancellationToken cancellationToken)
    {
        const byte Dark = 0x40;
        const byte Light = 0xC0;
        var pixels = Convert.FromHexString(
            BlurRow("404040FF404040FFC0C0C0FFC0C0C0FF", static (pixels, layout, token) => ImageSharpen.Unsharp(pixels, layout, OnePixel, OnePixel, token), cancellationToken));
        using (Assert.Multiple())
        {
            await Assert.That(pixels[PixelBytes]).IsLessThan(Dark);
            await Assert.That(pixels[PixelBytes + PixelBytes]).IsGreaterThan(Light);
            await Assert.That(pixels[PixelBytes - 1]).IsEqualTo(byte.MaxValue);
        }
    }

    /// <summary>Checks zero deviation, reach and amount leave the pixels alone.</summary>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ZeroSettings_ChangeNothing(CancellationToken cancellationToken)
    {
        const int Side = 3;
        using var frame = ImageFrame.Create(new(Side, Side));
        new SeededRandom(Side).NextBytes(frame.Pixels);
        var before = frame.Pixels.ToArray();
        ImageBlur.Gaussian(frame, 0, cancellationToken);
        ImageBlur.Box(frame, 0, cancellationToken);
        ImageSharpen.Unsharp(frame, OnePixel, 0, cancellationToken);
        await Assert.That(frame.Pixels.SequenceEqual(before)).IsTrue();
    }

    /// <summary>Checks deviations, reaches and amounts out of range are refused.</summary>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OutOfRangeSettings_Throw(CancellationToken cancellationToken)
    {
        using var frame = ImageFrame.Create(new(1, 1));
        using (Assert.Multiple())
        {
            await Assert.That(() => ImageBlur.Gaussian(frame, float.NaN, cancellationToken)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => ImageBlur.Gaussian(frame, TooWide, cancellationToken)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => ImageBlur.Box(frame, -1, cancellationToken)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => ImageSharpen.Unsharp(frame, OnePixel, TooStrong, cancellationToken)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => ImageSharpen.Unsharp(frame, -OnePixel, OnePixel, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        }
    }

    /// <summary>Runs an in-place operation on one row written in hex.</summary>
    /// <param name="hex">The premultiplied pixels.</param>
    /// <param name="operation">The operation.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The result in hex.</returns>
    private static string BlurRow(string hex, RowOperation operation, CancellationToken cancellationToken)
    {
        var pixels = Convert.FromHexString(hex);
        operation(pixels, ImageBufferLayout.Packed(new(pixels.Length / PixelBytes, 1)), cancellationToken);
        return Convert.ToHexString(pixels);
    }
}
