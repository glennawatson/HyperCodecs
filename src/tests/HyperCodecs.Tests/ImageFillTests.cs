// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks filling rectangles of premultiplied pixels.</summary>
public sealed class ImageFillTests
{
    /// <summary>The byte that marks pixels and padding a fill must not touch.</summary>
    private const byte Untouched = 0x5A;

    /// <summary>The alpha of a half-transparent colour.</summary>
    private const byte HalfAlpha = 128;

    /// <summary>A green intensity that premultiplies to 16 at half alpha.</summary>
    private const byte SomeGreen = 32;

    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>The width of the padded test buffer.</summary>
    private const int Width = 4;

    /// <summary>The height of the padded test buffer.</summary>
    private const int Height = 3;

    /// <summary>The padding bytes after each row of the test buffer.</summary>
    private const int Padding = 8;

    /// <summary>The row pitch of the test buffer.</summary>
    private const int Stride = (Width * PixelBytes) + Padding;

    /// <summary>A height that runs past the bottom of the test buffer.</summary>
    private const int TallArea = 5;

    /// <summary>A width that covers two pixels.</summary>
    private const int TwoPixels = 2;

    /// <summary>Gets the layout of the padded test buffer.</summary>
    private static ImageBufferLayout Layout => new(new(Width, Height), Stride);

    /// <summary>Checks a half-transparent fill shows the pixel underneath through its transparency.</summary>
    /// <param name="cancellationToken">Cancels the fill.</param>
    /// <returns>A task that completes when the pixel is verified.</returns>
    [Test]
    public async Task Fill_SourceOver_ShowsThePixelThroughTransparency(CancellationToken cancellationToken) =>
        await Assert.That(FillOne("0000FFFF", new(byte.MaxValue, 0, 0, HalfAlpha), ImageBlendMode.SourceOver, cancellationToken)).IsEqualTo("80007FFF");

    /// <summary>Checks plus adds each premultiplied channel and stops at 255.</summary>
    /// <param name="cancellationToken">Cancels the fill.</param>
    /// <returns>A task that completes when the pixel is verified.</returns>
    [Test]
    public async Task Fill_Plus_StopsEachChannelAt255(CancellationToken cancellationToken) =>
        await Assert.That(FillOne("C0100080", new(byte.MaxValue, SomeGreen, 0, HalfAlpha), ImageBlendMode.Plus, cancellationToken)).IsEqualTo("FF2000FF");

    /// <summary>Checks a clear colour drawn over leaves the pixel alone.</summary>
    /// <param name="cancellationToken">Cancels the fill.</param>
    /// <returns>A task that completes when the pixel is verified.</returns>
    [Test]
    public async Task Fill_ClearColourOver_ChangesNothing(CancellationToken cancellationToken) =>
        await Assert.That(FillOne("10203040", new(byte.MaxValue, byte.MaxValue, byte.MaxValue, 0), ImageBlendMode.SourceOver, cancellationToken)).IsEqualTo("10203040");

    /// <summary>Checks a rectangle running off the left and bottom edges fills only the pixels inside, and leaves padding alone.</summary>
    /// <param name="cancellationToken">Cancels the fill.</param>
    /// <returns>A task that completes when the buffer is verified.</returns>
    [Test]
    public async Task Fill_RectangleOffTheEdges_FillsOnlyTheInsidePart(CancellationToken cancellationToken)
    {
        var pixels = PaddedBuffer();
        byte[] opaque = [1, TwoPixels, Height, byte.MaxValue];
        ImageFill.Fill(pixels, Layout, new(-1, 1, TwoPixels + 1, TallArea), new(opaque[0], opaque[1], opaque[TwoPixels], byte.MaxValue), ImageBlendMode.Source, cancellationToken);
        using (Assert.Multiple())
        {
            for (var index = 0; index < pixels.Length; index++)
            {
                var filled = index % Stride < Width * PixelBytes && index % Stride / PixelBytes < TwoPixels && index / Stride >= 1;
                await Assert.That(pixels[index]).IsEqualTo(filled ? opaque[index % PixelBytes] : Untouched);
            }
        }
    }

    /// <summary>Checks a rectangle wholly outside the buffer changes nothing.</summary>
    /// <param name="cancellationToken">Cancels the fill.</param>
    /// <returns>A task that completes when the buffer is verified.</returns>
    [Test]
    public async Task Fill_RectangleOutside_ChangesNothing(CancellationToken cancellationToken)
    {
        var pixels = PaddedBuffer();
        var color = new ImageColor(1, 1, 1, byte.MaxValue);
        ImageFill.Fill(pixels, Layout, new(Width, 0, Width, Height), color, ImageBlendMode.Source, cancellationToken);
        ImageFill.Fill(pixels, Layout, new(int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue), color, ImageBlendMode.Source, cancellationToken);
        await Assert.That(pixels.AsSpan().ContainsAnyExcept(Untouched)).IsFalse();
    }

    /// <summary>Checks an unknown blend mode is refused.</summary>
    /// <param name="cancellationToken">Cancels the fill.</param>
    /// <returns>A task that completes when the check is verified.</returns>
    [Test]
    public async Task Fill_UnknownBlend_Throws(CancellationToken cancellationToken) =>
        await Assert.That(() => FillOne("00000000", new(1, 1, 1, 1), (ImageBlendMode)byte.MaxValue, cancellationToken)).Throws<ArgumentOutOfRangeException>();

    /// <summary>Fills one pixel written in hex.</summary>
    /// <param name="hex">The premultiplied pixel, alpha last.</param>
    /// <param name="color">The straight colour.</param>
    /// <param name="blend">The blend mode.</param>
    /// <param name="cancellationToken">Cancels the fill.</param>
    /// <returns>The filled pixel in hex.</returns>
    private static string FillOne(string hex, ImageColor color, ImageBlendMode blend, CancellationToken cancellationToken)
    {
        var pixel = Convert.FromHexString(hex);
        ImageFill.Fill(pixel, ImageBufferLayout.Packed(new(1, 1)), new(0, 0, 1, 1), color, blend, cancellationToken);
        return Convert.ToHexString(pixel);
    }

    /// <summary>Builds the padded test buffer filled with the untouched marker.</summary>
    /// <returns>The buffer.</returns>
    private static byte[] PaddedBuffer()
    {
        var pixels = new byte[Stride * Height];
        pixels.AsSpan().Fill(Untouched);
        return pixels;
    }
}
