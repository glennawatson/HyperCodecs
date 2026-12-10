// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks the edits that write into a caller's buffer against the forms that return a new image, for generated images.</summary>
public sealed class ImageEditsBufferFuzzTests
{
    /// <summary>The generated cases.</summary>
    private const int Cases = 300;

    /// <summary>The largest generated edge.</summary>
    private const int MostEdge = 40;

    /// <summary>Checks crop, both flips, the quarter turn and the nearest resize write the bytes the returning forms give.</summary>
    [Test]
    public void Edits_IntoBuffers_MatchTheReturnedImages() =>
        Gen.Select(
                Gen.Int[1, MostEdge],
                Gen.Int[1, MostEdge],
                Gen.Int[1, MostEdge],
                Gen.Int[1, MostEdge],
                Gen.Int,
                Gen.Int,
                Gen.Int,
                static (width, height, toWidth, toHeight, x, y, seed) => new EditCase(new(width, height), new(toWidth, toHeight), x, y, seed))
            .Sample(Matches, seed: "4dJz1Ag8oB6p", iter: Cases, threads: 1);

    /// <summary>Checks a destination that overlaps the source is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FlipHorizontal_OverlappingDestination_Throws()
    {
        const int Edge = 4;
        await Assert.That(static () =>
        {
            var pixels = new byte[new ImageSize(Edge, Edge).RedGreenBlueAlphaByteCount];
            ImageEdits.FlipHorizontal(pixels, new(Edge, Edge), pixels, CancellationToken.None);
        }).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks a crop reaching outside the image is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Crop_OutsideTheImage_Throws()
    {
        const int Edge = 4;
        await Assert.That(static () =>
        {
            var size = new ImageSize(Edge, Edge);
            ImageEdits.Crop(new byte[size.RedGreenBlueAlphaByteCount], size, new(1, 1, Edge, 1), new byte[size.RedGreenBlueAlphaByteCount], CancellationToken.None);
        }).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Runs every edit both ways and compares.</summary>
    /// <param name="test">The case.</param>
    /// <returns>Whether every pair matches.</returns>
    private static bool Matches(EditCase test)
    {
        var size = test.Size;
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        new SeededRandom(test.Seed).NextBytes(pixels);
        var image = new RedGreenBlueAlphaImage(size, pixels);
        var none = CancellationToken.None;
        var x = Math.Abs(test.X % size.Width);
        var y = Math.Abs(test.Y % size.Height);
        var area = new ImageRectangle(x, y, size.Width - x, size.Height - y);
        var turned = new ImageSize(size.Height, size.Width);
        return Same(ImageEdits.Crop(image, x, y, new(area.Width, area.Height), none), new(area.Width, area.Height), buffer => ImageEdits.Crop(pixels, size, area, buffer, none))
            && Same(ImageEdits.FlipHorizontal(image, none), size, buffer => ImageEdits.FlipHorizontal(pixels, size, buffer, none))
            && Same(ImageEdits.FlipVertical(image, none), size, buffer => ImageEdits.FlipVertical(pixels, size, buffer, none))
            && Same(ImageEdits.RotateClockwise(image, none), turned, buffer => ImageEdits.RotateClockwise(pixels, size, buffer, none))
            && Same(ImageEdits.ResizeNearest(image, test.To, none), test.To, buffer => ImageEdits.ResizeNearest(pixels, size, test.To, buffer, none));
    }

    /// <summary>Writes an edit into a new buffer and compares it with the returned image.</summary>
    /// <param name="expected">The returned image.</param>
    /// <param name="size">The output size.</param>
    /// <param name="write">Writes the edit into a buffer.</param>
    /// <returns>Whether the bytes and size match.</returns>
    private static bool Same(RedGreenBlueAlphaImage expected, ImageSize size, Action<byte[]> write)
    {
        var buffer = new byte[size.RedGreenBlueAlphaByteCount];
        write(buffer);
        return expected.Size == size && expected.Pixels.Span.SequenceEqual(buffer);
    }

    /// <summary>A generated edit case.</summary>
    /// <param name="Size">The image size.</param>
    /// <param name="To">The resize target.</param>
    /// <param name="X">Picks the crop's left edge.</param>
    /// <param name="Y">Picks the crop's top edge.</param>
    /// <param name="Seed">The pixel seed.</param>
    private sealed record EditCase(ImageSize Size, ImageSize To, int X, int Y, int Seed);
}
