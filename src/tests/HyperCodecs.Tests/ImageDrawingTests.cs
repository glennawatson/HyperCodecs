// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks drawing premultiplied images into part of a frame.</summary>
public sealed class ImageDrawingTests
{
    /// <summary>A half-transparent premultiplied red pixel, alpha last.</summary>
    private const string HalfRed = "80000080";

    /// <summary>An opaque blue pixel, alpha last.</summary>
    private const string OpaqueBlue = "0000FFFF";

    /// <summary>The byte that marks row padding and pixels a draw must not touch.</summary>
    private const byte Untouched = 0x5A;

    /// <summary>Checks that source-over shows the destination through the drawn pixel's transparency.</summary>
    /// <param name="cancellationToken">Cancels the draw.</param>
    /// <returns>A task that completes when the pixel is verified.</returns>
    [Test]
    public async Task Draw_SourceOver_ShowsTheDestinationThroughTransparency(CancellationToken cancellationToken)
    {
        var destination = Convert.FromHexString(OpaqueBlue);
        Draw(Convert.FromHexString(HalfRed), destination, ImageBlendMode.SourceOver, byte.MaxValue, cancellationToken);
        await Assert.That(Convert.ToHexString(destination)).IsEqualTo("80007FFF");
    }

    /// <summary>Checks that plus adds each channel and stops at 255.</summary>
    /// <param name="cancellationToken">Cancels the draw.</param>
    /// <returns>A task that completes when the pixel is verified.</returns>
    [Test]
    public async Task Draw_Plus_StopsEachChannelAt255(CancellationToken cancellationToken)
    {
        var destination = Convert.FromHexString("C0100080");
        Draw(Convert.FromHexString("80100080"), destination, ImageBlendMode.Plus, byte.MaxValue, cancellationToken);
        await Assert.That(Convert.ToHexString(destination)).IsEqualTo("FF2000FF");
    }

    /// <summary>Checks that source replaces the destination, even with a transparent pixel.</summary>
    /// <param name="cancellationToken">Cancels the draw.</param>
    /// <returns>A task that completes when the pixel is verified.</returns>
    [Test]
    public async Task Draw_Source_ReplacesTheDestination(CancellationToken cancellationToken)
    {
        var destination = Convert.FromHexString(OpaqueBlue);
        Draw(new byte[ImageSize.PixelBytes], destination, ImageBlendMode.Source, byte.MaxValue, cancellationToken);
        await Assert.That(Convert.ToHexString(destination)).IsEqualTo("00000000");
    }

    /// <summary>Checks that opacity scales every channel of the drawn pixel before it is blended.</summary>
    /// <param name="cancellationToken">Cancels the draw.</param>
    /// <returns>A task that completes when the pixel is verified.</returns>
    [Test]
    public async Task Draw_HalfOpacity_ScalesTheDrawnPixel(CancellationToken cancellationToken)
    {
        const byte Half = 128;
        var destination = new byte[ImageSize.PixelBytes];
        Draw(Convert.FromHexString("FF4000FF"), destination, ImageBlendMode.SourceOver, Half, cancellationToken);
        await Assert.That(Convert.ToHexString(destination)).IsEqualTo("80200080");
    }

    /// <summary>Checks that a clip and the frame edges limit the draw, and that row padding is never written.</summary>
    /// <param name="cancellationToken">Cancels the draw.</param>
    /// <returns>A task that completes when the frame is verified.</returns>
    [Test]
    public async Task Draw_ClippedAndPartlyOutside_WritesOnlyTheVisiblePixels(CancellationToken cancellationToken)
    {
        const int Side = 4;
        const int PaddedStride = (Side + 1) * ImageSize.PixelBytes;
        var frame = new ImageBufferLayout(new(Side, Side), PaddedStride);
        var destination = Enumerable.Repeat(Untouched, PaddedStride * Side).ToArray();
        var source = Enumerable.Repeat(byte.MaxValue, Side * Side * ImageSize.PixelBytes).ToArray();
        var options = new ImageDrawOptions(new(0, 0, Side, Side), new(-1, 1, Side, Side), ImageSampling.Nearest, ImageBlendMode.Source) { Clip = new(0, 0, Side, Side - 1) };
        ImageDrawing.DrawPremultiplied(source, ImageBufferLayout.Packed(new(Side, Side)), destination, frame, options, cancellationToken);
        for (var y = 0; y < Side; y++)
        {
            for (var x = 0; x <= Side; x++)
            {
                var drawn = x < Side - 1 && y is >= 1 and < Side - 1;
                var expected = drawn ? byte.MaxValue : Untouched;
                await Assert.That(destination[(y * PaddedStride) + (x * ImageSize.PixelBytes)]).IsEqualTo(expected).Because($"pixel ({x}, {y})");
            }
        }
    }

    /// <summary>Checks that a target with no visible pixels draws nothing.</summary>
    /// <param name="cancellationToken">Cancels the draw.</param>
    /// <returns>A task that completes when the frame is verified.</returns>
    [Test]
    public async Task Draw_TargetOutsideTheFrame_DrawsNothing(CancellationToken cancellationToken)
    {
        const int Far = 10;
        var destination = new[] { Untouched, Untouched, Untouched, Untouched };
        var options = new ImageDrawOptions(new(0, 0, 1, 1), new(Far, Far, 1, 1), ImageSampling.Bilinear, ImageBlendMode.Source);
        ImageDrawing.DrawPremultiplied(Convert.FromHexString(OpaqueBlue), ImageBufferLayout.Packed(new(1, 1)), destination, ImageBufferLayout.Packed(new(1, 1)), options, cancellationToken);
        await Assert.That(Array.TrueForAll(destination, static value => value == Untouched)).IsTrue();
    }

    /// <summary>Checks that invalid arguments throw before the destination is written.</summary>
    /// <param name="cancellationToken">Cancels the draw.</param>
    /// <returns>A task that completes when every error is verified.</returns>
    [Test]
    public async Task Draw_InvalidArguments_ThrowWithoutWriting(CancellationToken cancellationToken)
    {
        const int UndefinedMode = 9;
        const int WiderThanTheSource = 2;
        var one = ImageBufferLayout.Packed(new(1, 1));
        var source = Convert.FromHexString(OpaqueBlue);
        var destination = new[] { Untouched, Untouched, Untouched, Untouched };
        var whole = new ImageRectangle(0, 0, 1, 1);
        ImageDrawOptions[] invalid =
        [
            new(new(0, 0, WiderThanTheSource, 1), whole, ImageSampling.Nearest, ImageBlendMode.Source),
            new(new(-1, 0, 1, 1), whole, ImageSampling.Nearest, ImageBlendMode.Source),
            new(new(0, 0, 0, 1), whole, ImageSampling.Nearest, ImageBlendMode.Source),
            new(whole, new(0, 0, -1, 1), ImageSampling.Nearest, ImageBlendMode.Source),
            new(whole, whole, (ImageSampling)UndefinedMode, ImageBlendMode.Source),
            new(whole, whole, ImageSampling.Nearest, (ImageBlendMode)UndefinedMode),
            new(whole, whole, ImageSampling.Nearest, ImageBlendMode.Source) { Clip = new(0, 0, 1, -1) },
        ];
        foreach (var options in invalid)
        {
            await Assert.That(() => ImageDrawing.DrawPremultiplied(source, one, destination, one, options, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        }

        var valid = new ImageDrawOptions(whole, whole, ImageSampling.Nearest, ImageBlendMode.Source);
        await Assert.That(() => ImageDrawing.DrawPremultiplied(source, one, destination.AsSpan(1), one, valid, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => ImageDrawing.DrawPremultiplied(source, new(new(1, 1), 1), destination, one, valid, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => ImageDrawing.DrawPremultiplied(destination, one, destination, one, valid, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(Array.TrueForAll(destination, static value => value == Untouched)).IsTrue();
    }

    /// <summary>Checks that a cancelled draw leaves the destination alone.</summary>
    /// <returns>A task that completes when cancellation is verified.</returns>
    [Test]
    public async Task Draw_Cancelled_DoesNotWrite()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var destination = new[] { Untouched, Untouched, Untouched, Untouched };
        await Assert.That(() => Draw(Convert.FromHexString(OpaqueBlue), destination, ImageBlendMode.Source, byte.MaxValue, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(Array.TrueForAll(destination, static value => value == Untouched)).IsTrue();
    }

    /// <summary>Draws one source pixel onto one destination pixel.</summary>
    /// <param name="source">The source pixel.</param>
    /// <param name="destination">The destination pixel.</param>
    /// <param name="blend">The blend mode.</param>
    /// <param name="opacity">The opacity.</param>
    /// <param name="cancellationToken">Cancels the draw.</param>
    private static void Draw(byte[] source, byte[] destination, ImageBlendMode blend, byte opacity, CancellationToken cancellationToken)
    {
        var one = ImageBufferLayout.Packed(new(1, 1));
        var whole = new ImageRectangle(0, 0, 1, 1);
        var options = new ImageDrawOptions(whole, whole, ImageSampling.Nearest, blend) { Opacity = opacity };
        ImageDrawing.DrawPremultiplied(source, one, destination, one, options, cancellationToken);
    }
}
