// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks canvas resizing and padding against a pixel-by-pixel reference, for generated frames.</summary>
public sealed class ImageCanvasFuzzTests
{
    /// <summary>The generated cases.</summary>
    private const int Cases = 300;

    /// <summary>The largest generated side.</summary>
    private const int LargestSide = 24;

    /// <summary>The most pixels a pad adds at an edge.</summary>
    private const int LargestPad = 8;

    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>The index of alpha.</summary>
    private const int AlphaIndex = 3;

    /// <summary>The last anchor value.</summary>
    private const int LastAnchor = (int)ImageAnchor.BottomRight;

    /// <summary>Gets generated canvas resizes.</summary>
    private static Gen<CanvasCase> Resizes { get; } =
        Gen.Select(Sizes(), Sizes(), Gen.Int[0, LastAnchor], Gen.UInt, Gen.UInt, NewResize);

    /// <summary>Gets generated pads, some cutting edges off.</summary>
    private static Gen<PadCase> Pads { get; } =
        Gen.Select(Sizes(), Gen.Int[-LargestPad, LargestPad].Array[PixelBytes], Gen.UInt, Gen.UInt, NewPad);

    /// <summary>Checks a resized canvas holds the source at its anchored place and the background everywhere else.</summary>
    [Test]
    public void Resize_GeneratedCanvases_MatchTheReference() =>
        Resizes.Sample(ResizeMatches, seed: "4kVz9Rr1mQp2", iter: Cases, threads: 1);

    /// <summary>Checks a padded canvas holds the source shifted by the left and top thickness and the background everywhere else.</summary>
    [Test]
    public void Pad_GeneratedThicknesses_MatchTheReference() =>
        Pads.Sample(PadMatches, seed: "8Tq3wLn6Jc0x", iter: Cases, threads: 1);

    /// <summary>Checks a placement keeps the content's size and, when the content fits, keeps it inside the space.</summary>
    [Test]
    public void Place_GeneratedSizes_FitWhenTheyCan() =>
        Gen.Select(Sizes(), Sizes(), Gen.Int[0, LastAnchor], static (content, space, anchor) => new PlaceCase(content, space, (ImageAnchor)anchor))
            .Sample(PlaceFits, seed: "2Hd7nBs5Ye9v", iter: Cases, threads: 1);

    /// <summary>Gets generated sizes.</summary>
    /// <returns>The generator.</returns>
    private static Gen<ImageSize> Sizes() => Gen.Select(Gen.Int[1, LargestSide], Gen.Int[1, LargestSide], static (width, height) => new ImageSize(width, height));

    /// <summary>Makes a generated resize.</summary>
    /// <param name="source">The source size.</param>
    /// <param name="target">The canvas size.</param>
    /// <param name="anchor">The anchor, as a number.</param>
    /// <param name="seed">The source pixels' seed.</param>
    /// <param name="background">The background colour, as a word.</param>
    /// <returns>The case.</returns>
    private static CanvasCase NewResize(ImageSize source, ImageSize target, int anchor, uint seed, uint background) =>
        new(source, target, (ImageAnchor)anchor, seed, ToColor(background));

    /// <summary>Makes a generated pad.</summary>
    /// <param name="source">The source size.</param>
    /// <param name="edges">The left, top, right and bottom thicknesses.</param>
    /// <param name="seed">The source pixels' seed.</param>
    /// <param name="background">The background colour, as a word.</param>
    /// <returns>The case.</returns>
    private static PadCase NewPad(ImageSize source, int[] edges, uint seed, uint background) =>
        new(source, new(edges[0], edges[1], edges[2], edges[AlphaIndex]), seed, ToColor(background));

    /// <summary>Resizes one canvas and compares every pixel with the reference.</summary>
    /// <param name="canvas">The case.</param>
    /// <returns>Whether every pixel matches.</returns>
    private static bool ResizeMatches(CanvasCase canvas)
    {
        using var source = Pixels(canvas.Source, canvas.Seed);
        using var result = ImageCanvas.Resize(source, canvas.Target, canvas.Anchor, canvas.Background, CancellationToken.None);
        var place = ImageAnchors.Place(canvas.Source, canvas.Target, canvas.Anchor);
        return result.Size == canvas.Target && Matches(source, result, place.X, place.Y, canvas.Background);
    }

    /// <summary>Pads one canvas and compares every pixel with the reference; a pad leaving no pixels must throw.</summary>
    /// <param name="pad">The case.</param>
    /// <returns>Whether every pixel matches.</returns>
    private static bool PadMatches(PadCase pad)
    {
        using var source = Pixels(pad.Source, pad.Seed);
        var width = pad.Source.Width + pad.Thickness.Left + pad.Thickness.Right;
        var height = pad.Source.Height + pad.Thickness.Top + pad.Thickness.Bottom;
        if (width <= 0 || height <= 0)
        {
            return Throws(source, pad);
        }

        using var result = ImageCanvas.Pad(source, pad.Thickness, pad.Background, CancellationToken.None);
        return result.Size == new ImageSize(width, height) && Matches(source, result, pad.Thickness.Left, pad.Thickness.Top, pad.Background);
    }

    /// <summary>Checks a pad that leaves no pixels throws.</summary>
    /// <param name="source">The source.</param>
    /// <param name="pad">The case.</param>
    /// <returns>Whether it threw.</returns>
    private static bool Throws(ImageFrame source, PadCase pad)
    {
        try
        {
            using var result = ImageCanvas.Pad(source, pad.Thickness, pad.Background, CancellationToken.None);
            return false;
        }
        catch (ArgumentOutOfRangeException)
        {
            return true;
        }
    }

    /// <summary>Checks a placement keeps the content's size and sits inside the space when the content fits.</summary>
    /// <param name="place">The case.</param>
    /// <returns>Whether the placement holds.</returns>
    private static bool PlaceFits(PlaceCase place)
    {
        var area = ImageAnchors.Place(place.Content, place.Space, place.Anchor);
        var fitsAcross = place.Content.Width > place.Space.Width || (area.X >= 0 && area.X + area.Width <= place.Space.Width);
        var fitsDown = place.Content.Height > place.Space.Height || (area.Y >= 0 && area.Y + area.Height <= place.Space.Height);
        return area.Width == place.Content.Width && area.Height == place.Content.Height && fitsAcross && fitsDown;
    }

    /// <summary>Compares every result pixel with the source pixel it covers, or the background where it covers none.</summary>
    /// <param name="source">The source.</param>
    /// <param name="result">The result.</param>
    /// <param name="left">Where the source's left edge sits in the result.</param>
    /// <param name="top">Where the source's top edge sits in the result.</param>
    /// <param name="background">The background.</param>
    /// <returns>Whether every pixel matches.</returns>
    private static bool Matches(ImageFrame source, ImageFrame result, int left, int top, ImageColor background)
    {
        var fill = background.PremultipliedWord;
        for (var y = 0; y < result.Size.Height; y++)
        {
            for (var x = 0; x < result.Size.Width; x++)
            {
                var sourceX = x - left;
                var sourceY = y - top;
                var inside = (uint)sourceX < (uint)source.Size.Width && (uint)sourceY < (uint)source.Size.Height;
                var expected = inside ? Word(source, sourceX, sourceY) : fill;
                if (Word(result, x, y) != expected)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Reads one pixel.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The pixel as a word.</returns>
    private static uint Word(ImageFrame frame, int x, int y) =>
        BinaryPrimitives.ReadUInt32LittleEndian(frame.Pixels[((y * frame.Layout.Stride) + (x * PixelBytes))..]);

    /// <summary>Gets a straight colour from a word.</summary>
    /// <param name="word">The word, red in the lowest byte.</param>
    /// <returns>The colour.</returns>
    private static ImageColor ToColor(uint word)
    {
        const int GreenShift = 8;
        const int BlueShift = 16;
        const int AlphaShift = 24;
        return new((byte)word, (byte)(word >> GreenShift), (byte)(word >> BlueShift), (byte)(word >> AlphaShift));
    }

    /// <summary>Makes a frame of seeded pixels.</summary>
    /// <param name="size">The size.</param>
    /// <param name="seed">The seed.</param>
    /// <returns>The frame.</returns>
    private static ImageFrame Pixels(ImageSize size, uint seed)
    {
        const int FirstShift = 13;
        const int SecondShift = 17;
        const int ThirdShift = 5;
        var straight = new byte[size.RedGreenBlueAlphaByteCount];
        var state = seed | 1;
        for (var index = 0; index < straight.Length; index++)
        {
            state ^= state << FirstShift;
            state ^= state >> SecondShift;
            state ^= state << ThirdShift;
            straight[index] = (byte)state;
        }

        return ImageFrame.FromStraight(straight, size, CancellationToken.None);
    }

    /// <summary>A generated canvas resize.</summary>
    /// <param name="Source">The source size.</param>
    /// <param name="Target">The canvas size.</param>
    /// <param name="Anchor">The anchor.</param>
    /// <param name="Seed">The source pixels' seed.</param>
    /// <param name="Background">The background colour.</param>
    private sealed record CanvasCase(ImageSize Source, ImageSize Target, ImageAnchor Anchor, uint Seed, ImageColor Background);

    /// <summary>A generated pad.</summary>
    /// <param name="Source">The source size.</param>
    /// <param name="Thickness">The thicknesses.</param>
    /// <param name="Seed">The source pixels' seed.</param>
    /// <param name="Background">The background colour.</param>
    private sealed record PadCase(ImageSize Source, ImageThickness Thickness, uint Seed, ImageColor Background);

    /// <summary>A generated placement.</summary>
    /// <param name="Content">The content size.</param>
    /// <param name="Space">The space size.</param>
    /// <param name="Anchor">The anchor.</param>
    private sealed record PlaceCase(ImageSize Content, ImageSize Space, ImageAnchor Anchor);
}
