// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks edits that can return their input and resizes that keep one dimension.</summary>
public sealed class ImageEditsEdgeTests
{
    /// <summary>The width of the sample image.</summary>
    private const int Width = 3;

    /// <summary>The height of the sample image.</summary>
    private const int Height = 2;

    /// <summary>Returns the same image when the crop covers all of it.</summary>
    /// <param name="cancellationToken">Cancels the crop.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Crop_WholeImage_ReturnsSameInstance(CancellationToken cancellationToken)
    {
        var image = CreateImage(Width, Height);
        await Assert.That(ReferenceEquals(ImageEdits.Crop(image, 0, 0, new(Width, Height), cancellationToken), image)).IsTrue();
    }

    /// <summary>Returns the same image when mirroring a single column.</summary>
    /// <param name="cancellationToken">Cancels the flip.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FlipHorizontal_SingleColumn_ReturnsSameInstance(CancellationToken cancellationToken)
    {
        var image = CreateImage(1, Height);
        await Assert.That(ReferenceEquals(ImageEdits.FlipHorizontal(image, cancellationToken), image)).IsTrue();
    }

    /// <summary>Returns the same image when mirroring a single row.</summary>
    /// <param name="cancellationToken">Cancels the flip.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FlipVertical_SingleRow_ReturnsSameInstance(CancellationToken cancellationToken)
    {
        var image = CreateImage(Width, 1);
        await Assert.That(ReferenceEquals(ImageEdits.FlipVertical(image, cancellationToken), image)).IsTrue();
    }

    /// <summary>Copies rows unchanged when only the height changes.</summary>
    /// <param name="cancellationToken">Cancels the resize.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ResizeNearest_SameWidth_CopiesRows(CancellationToken cancellationToken)
    {
        var image = CreateImage(Width, Height);
        var resized = ImageEdits.ResizeNearest(image, new(Width, Height * Height), cancellationToken);
        await Assert.That(resized.Pixels.Span[..(Width * ImageSize.PixelBytes)].SequenceEqual(image.Pixels.Span[..(Width * ImageSize.PixelBytes)])).IsTrue();
    }

    /// <summary>Builds an image of ascending bytes.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>The image.</returns>
    private static RedGreenBlueAlphaImage CreateImage(int width, int height)
    {
        var size = new ImageSize(width, height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        for (var index = 0; index < pixels.Length; index++)
        {
            pixels[index] = (byte)index;
        }

        return new(size, pixels);
    }
}
