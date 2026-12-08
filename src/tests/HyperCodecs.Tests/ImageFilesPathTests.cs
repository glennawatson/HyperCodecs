// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks the SVG loader and the extension check of the file saver.</summary>
public sealed class ImageFilesPathTests
{
    /// <summary>The width and height of the rendered viewport.</summary>
    private const int Side = 4;

    /// <summary>Renders an SVG file at the requested viewport.</summary>
    /// <param name="cancellationToken">Cancels reading and rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task LoadSvgAsync_SimpleDocument_RendersViewport(CancellationToken cancellationToken)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Path.GetRandomFileName()}.svg");
        await File.WriteAllTextAsync(path, "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"2\" height=\"2\"><rect width=\"2\" height=\"2\" fill=\"#ff0000\"/></svg>", cancellationToken);
        try
        {
            var image = await ImageFiles.LoadSvgAsync(path, new(Side, Side), cancellationToken);
            await Assert.That(image.Size).IsEqualTo(new(Side, Side));
            await Assert.That(image.Pixels.Span[0]).IsEqualTo(byte.MaxValue);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Rejects a destination whose extension names no encoder.</summary>
    /// <param name="cancellationToken">Cancels saving.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SaveAsync_UnknownExtension_Throws(CancellationToken cancellationToken)
    {
        var image = new RedGreenBlueAlphaImage(new(1, 1), new byte[ImageSize.PixelBytes]);
        var path = Path.Combine(Path.GetTempPath(), $"{Path.GetRandomFileName()}.unknownformat");
        await Assert.That(async () => await ImageFiles.SaveAsync(path, image, cancellationToken)).Throws<NotSupportedException>();
    }
}
