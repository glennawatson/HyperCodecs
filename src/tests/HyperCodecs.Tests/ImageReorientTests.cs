// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks copying areas of images upright from each Exif orientation.</summary>
public sealed class ImageReorientTests
{
    /// <summary>The width of the 3 by 2 test image.</summary>
    private const int Width = 3;

    /// <summary>The height of the 3 by 2 test image.</summary>
    private const int Height = 2;

    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>The middle 2 by 2 of a 4 by 3 image numbered 1 to 12, mirrored left to right.</summary>
    private static readonly uint[] CroppedAndMirrored = [7, 6, 11, 10];

    /// <summary>Checks each orientation lays out the pixels of a 3 by 2 image, numbered 1 to 6 in reading order, as Exif 2.3 describes.</summary>
    /// <param name="orientation">The orientation.</param>
    /// <param name="expected">The result's pixel numbers in reading order.</param>
    /// <param name="cancellationToken">Cancels the copy.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ExifOrientation.None, new uint[] { 1, 2, 3, 4, 5, 6 })]
    [Arguments(ExifOrientation.TopLeft, new uint[] { 1, 2, 3, 4, 5, 6 })]
    [Arguments(ExifOrientation.TopRight, new uint[] { 3, 2, 1, 6, 5, 4 })]
    [Arguments(ExifOrientation.BottomRight, new uint[] { 6, 5, 4, 3, 2, 1 })]
    [Arguments(ExifOrientation.BottomLeft, new uint[] { 4, 5, 6, 1, 2, 3 })]
    [Arguments(ExifOrientation.LeftTop, new uint[] { 1, 4, 2, 5, 3, 6 })]
    [Arguments(ExifOrientation.RightTop, new uint[] { 4, 1, 5, 2, 6, 3 })]
    [Arguments(ExifOrientation.RightBottom, new uint[] { 6, 3, 5, 2, 4, 1 })]
    [Arguments(ExifOrientation.LeftBottom, new uint[] { 3, 6, 2, 5, 1, 4 })]
    public async Task Copy_EachOrientation_LaysOutPixelsUpright(ExifOrientation orientation, uint[] expected, CancellationToken cancellationToken)
    {
        uint[] source = [1, 2, 3, 4, 5, 6];
        var size = ImageReorient.GetSize(new(Width, Height), orientation);
        var result = new uint[source.Length];
        ImageReorient.Copy(
            MemoryMarshal.AsBytes(source.AsSpan()),
            ImageBufferLayout.Packed(new(Width, Height)),
            new(0, 0, Width, Height),
            orientation,
            MemoryMarshal.AsBytes(result.AsSpan()),
            ImageBufferLayout.Packed(size),
            cancellationToken);
        await Assert.That(result).IsEquivalentTo(expected);
    }

    /// <summary>Checks a quarter turn clockwise of a frame matches the existing image rotation.</summary>
    /// <param name="side">The image width.</param>
    /// <param name="tall">The image height.</param>
    /// <param name="cancellationToken">Cancels the copy.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(37, 70)]
    [Arguments(529, 513)]
    public async Task ToFrame_RightTop_MatchesRotateClockwise(int side, int tall, CancellationToken cancellationToken)
    {
        var pixels = new byte[side * tall * PixelBytes];
        new SeededRandom(side).NextBytes(pixels);
        for (var alpha = PixelBytes - 1; alpha < pixels.Length; alpha += PixelBytes)
        {
            pixels[alpha] = byte.MaxValue;
        }

        var image = RedGreenBlueAlphaImage.CopyFrom(new(side, tall), pixels, cancellationToken);
        using var frame = ImageFrame.FromStraight(image, cancellationToken);
        using var turned = ImageReorient.ToFrame(frame, new(0, 0, side, tall), ExifOrientation.RightTop, cancellationToken);
        var expected = ImageEdits.RotateClockwise(image, cancellationToken);
        using (Assert.Multiple())
        {
            await Assert.That(turned.Size).IsEqualTo(expected.Size);
            await Assert.That(turned.Pixels.SequenceEqual(expected.Pixels.Span)).IsTrue();
        }
    }

    /// <summary>Checks an area inside a padded buffer is cropped out and mirrored.</summary>
    /// <param name="cancellationToken">Cancels the copy.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Copy_AreaOfPaddedBuffer_CropsAndMirrors(CancellationToken cancellationToken)
    {
        const int Stride = 5;
        uint[] source = [1, 2, 3, 4, 0, 5, 6, 7, 8, 0, 9, 10, 11, 12, 0];
        var result = new uint[Height * Height];
        ImageReorient.Copy(
            MemoryMarshal.AsBytes(source.AsSpan()),
            new(new(PixelBytes, Width), Stride * PixelBytes),
            new(1, 1, Height, Height),
            ExifOrientation.TopRight,
            MemoryMarshal.AsBytes(result.AsSpan()),
            ImageBufferLayout.Packed(new(Height, Height)),
            cancellationToken);
        await Assert.That(result).IsEquivalentTo(CroppedAndMirrored);
    }

    /// <summary>Checks areas outside the source and destinations of the wrong size are refused.</summary>
    /// <param name="cancellationToken">Cancels the copy.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Copy_BadAreaOrSize_Throws(CancellationToken cancellationToken)
    {
        using var frame = ImageFrame.Create(new(Width, Height));
        using (Assert.Multiple())
        {
            await Assert.That(() => ImageReorient.ToFrame(frame, new(1, 0, Width, Height), ExifOrientation.None, cancellationToken)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => ImageReorient.ToFrame(frame, new(0, 0, 0, Height), ExifOrientation.None, cancellationToken)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => ImageReorient.ToFrame(frame, new(0, 0, Width, Height), (ExifOrientation)PastLastOrientation(), cancellationToken)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => CopyIntoWrongSize(cancellationToken)).Throws<ArgumentOutOfRangeException>();
        }
    }

    /// <summary>Checks a destination that overlaps the source is refused.</summary>
    /// <param name="cancellationToken">Cancels the copy.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Copy_OverlappingBuffers_Throws(CancellationToken cancellationToken) =>
        await Assert.That(() => CopyOntoItself(cancellationToken)).Throws<ArgumentException>();

    /// <summary>Gets an orientation value past the last defined one.</summary>
    /// <returns>The value.</returns>
    private static int PastLastOrientation() => (int)ExifOrientation.LeftBottom + 1;

    /// <summary>Mirrors a buffer into itself.</summary>
    /// <param name="cancellationToken">Cancels the copy.</param>
    private static void CopyOntoItself(CancellationToken cancellationToken)
    {
        var pixels = new byte[Width * Height * PixelBytes];
        var layout = ImageBufferLayout.Packed(new(Width, Height));
        ImageReorient.Copy(pixels, layout, new(0, 0, Width, Height), ExifOrientation.TopRight, pixels, layout, cancellationToken);
    }

    /// <summary>Copies a 3 by 2 area into a 3 by 2 destination with a quarter turn, which needs 2 by 3.</summary>
    /// <param name="cancellationToken">Cancels the copy.</param>
    private static void CopyIntoWrongSize(CancellationToken cancellationToken)
    {
        var pixels = new byte[Width * Height * PixelBytes];
        var result = new byte[pixels.Length];
        var layout = ImageBufferLayout.Packed(new(Width, Height));
        ImageReorient.Copy(pixels, layout, new(0, 0, Width, Height), ExifOrientation.RightTop, result, layout, cancellationToken);
    }
}
