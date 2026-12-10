// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks compositing layers with blend modes and Porter-Duff operators.</summary>
public sealed class ImageCompositeTests
{
    /// <summary>Half opacity.</summary>
    private const float Half = 0.5F;

    /// <summary>Opaque white.</summary>
    private const string White = "FFFFFFFF";

    /// <summary>Opaque red.</summary>
    private const string Red = "FF0000FF";

    /// <summary>Opaque mid grey.</summary>
    private const string Grey = "808080FF";

    /// <summary>Checks an opaque layer drawn normally replaces the pixels beneath.</summary>
    /// <param name="cancellationToken">Cancels the draw.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Normal_OpaqueLayer_ReplacesThePixels(CancellationToken cancellationToken) =>
        await Assert.That(Composite(White, Red, ImageCompositeOptions.Normal, cancellationToken)).IsEqualTo(Red);

    /// <summary>Checks a half-transparent premultiplied layer mixes evenly with white.</summary>
    /// <param name="cancellationToken">Cancels the draw.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Normal_HalfTransparentLayer_MixesEvenly(CancellationToken cancellationToken) =>
        await Assert.That(Composite(White, "80000080", ImageCompositeOptions.Normal, cancellationToken)).IsEqualTo("FF7F7FFF");

    /// <summary>Checks multiply darkens grey beneath red to dark red.</summary>
    /// <param name="cancellationToken">Cancels the draw.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Multiply_RedOverGrey_GivesDarkRed(CancellationToken cancellationToken) =>
        await Assert.That(Composite(Grey, Red, Options(ImageLayerBlend.Multiply, ImageCompositeOperator.SourceOver, 1), cancellationToken)).IsEqualTo("800000FF");

    /// <summary>Checks screen lightens grey beneath red.</summary>
    /// <param name="cancellationToken">Cancels the draw.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Screen_RedOverGrey_Lightens(CancellationToken cancellationToken) =>
        await Assert.That(Composite(Grey, Red, Options(ImageLayerBlend.Screen, ImageCompositeOperator.SourceOver, 1), cancellationToken)).IsEqualTo("FF8080FF");

    /// <summary>Checks difference of identical colours is black.</summary>
    /// <param name="cancellationToken">Cancels the draw.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Difference_SameColour_IsBlack(CancellationToken cancellationToken) =>
        await Assert.That(Composite("4080C0FF", "4080C0FF", Options(ImageLayerBlend.Difference, ImageCompositeOperator.SourceOver, 1), cancellationToken)).IsEqualTo("000000FF");

    /// <summary>Checks source-in keeps the layer only where the pixels beneath are opaque.</summary>
    /// <param name="cancellationToken">Cancels the draw.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SourceIn_OverTransparentAndOpaque_KeepsOnlyTheOpaquePart(CancellationToken cancellationToken) =>
        await Assert.That(Composite("00000000FFFFFFFF", "00FF00FF00FF00FF", Options(ImageLayerBlend.Normal, ImageCompositeOperator.SourceIn, 1), cancellationToken))
            .IsEqualTo("0000000000FF00FF");

    /// <summary>Checks destination-out punches a hole where the layer is opaque.</summary>
    /// <param name="cancellationToken">Cancels the draw.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DestinationOut_OpaqueLayer_PunchesAHole(CancellationToken cancellationToken) =>
        await Assert.That(Composite("FF0000FFFF0000FF", "000000FF00000000", Options(ImageLayerBlend.Normal, ImageCompositeOperator.DestinationOut, 1), cancellationToken))
            .IsEqualTo("00000000FF0000FF");

    /// <summary>Checks half opacity halves a normal layer's effect.</summary>
    /// <param name="cancellationToken">Cancels the draw.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Opacity_Half_HalvesTheLayer(CancellationToken cancellationToken) =>
        await Assert.That(Composite("000000FF", White, Options(ImageLayerBlend.Normal, ImageCompositeOperator.SourceOver, Half), cancellationToken)).IsEqualTo(Grey);

    /// <summary>Checks a layer hanging off the corner only changes the pixels it covers.</summary>
    /// <param name="cancellationToken">Cancels the draw.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Draw_LayerOffTheCorner_ChangesOnlyTheOverlap(CancellationToken cancellationToken)
    {
        const int Side = 2;
        using var below = ImageFrame.Create(new(Side, Side));
        using var above = ImageFrame.Create(new(Side, Side));
        ImageFill.Fill(above, new(0, 0, Side, Side), new(byte.MaxValue, 0, 0, byte.MaxValue), ImageBlendMode.Source, cancellationToken);
        ImageComposite.Draw(below, above, 1, -1, ImageCompositeOptions.Normal, cancellationToken);
        await Assert.That(Convert.ToHexString(below.Pixels)).IsEqualTo("00000000FF0000FF0000000000000000");
    }

    /// <summary>Checks unusable arguments are refused.</summary>
    /// <param name="cancellationToken">Cancels the draws.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Draw_UnusableArguments_Throw(CancellationToken cancellationToken)
    {
        const float TooOpaque = 2;
        const int UnknownBlend = 99;
        using var frame = ImageFrame.Create(new(1, 1));
        using var layer = ImageFrame.Create(new(1, 1));
        using (Assert.Multiple())
        {
            await Assert.That(() => ImageComposite.Draw(frame, layer, 0, 0, Options(ImageLayerBlend.Normal, ImageCompositeOperator.SourceOver, TooOpaque), cancellationToken))
                .Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => ImageComposite.Draw(frame, layer, 0, 0, Options((ImageLayerBlend)UnknownBlend, ImageCompositeOperator.SourceOver, 1), cancellationToken))
                .Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => ImageComposite.Draw(frame, frame, 0, 0, ImageCompositeOptions.Normal, cancellationToken)).Throws<ArgumentException>();
        }
    }

    /// <summary>Builds options.</summary>
    /// <param name="blend">The blend.</param>
    /// <param name="compositeOperator">The operator.</param>
    /// <param name="opacity">The opacity.</param>
    /// <returns>The options.</returns>
    private static ImageCompositeOptions Options(ImageLayerBlend blend, ImageCompositeOperator compositeOperator, float opacity) => new(blend, compositeOperator, opacity);

    /// <summary>Composites one row written in hex onto another of the same width.</summary>
    /// <param name="below">The premultiplied pixels beneath.</param>
    /// <param name="above">The premultiplied layer.</param>
    /// <param name="options">The options.</param>
    /// <param name="cancellationToken">Cancels the draw.</param>
    /// <returns>The result in hex.</returns>
    private static string Composite(string below, string above, ImageCompositeOptions options, CancellationToken cancellationToken)
    {
        const int PixelBytes = 4;
        var destination = Convert.FromHexString(below);
        var layer = Convert.FromHexString(above);
        var layout = ImageBufferLayout.Packed(new(destination.Length / PixelBytes, 1));
        ImageComposite.Draw(destination, layout, layer, layout, new(0, 0, options), cancellationToken);
        return Convert.ToHexString(destination);
    }
}
