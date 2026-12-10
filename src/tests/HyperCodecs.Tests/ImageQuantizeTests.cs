// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks choosing palettes and mapping images to them.</summary>
public sealed class ImageQuantizeTests
{
    /// <summary>The generated images.</summary>
    private const int Cases = 120;

    /// <summary>The largest generated side.</summary>
    private const int LargestSide = 48;

    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>The index of alpha.</summary>
    private const int AlphaIndex = 3;

    /// <summary>The fewest palette entries.</summary>
    private const int FewestColors = 2;

    /// <summary>The last dither value.</summary>
    private const int LastDither = (int)ImageDither.Ordered;

    /// <summary>The spacing of the colours in the exact-recovery test.</summary>
    private const int Spacing = 16;

    /// <summary>The bits in a channel.</summary>
    private const int ChannelBits = 8;

    /// <summary>The width of a search grid cell.</summary>
    private const int CellWidth = 4;

    /// <summary>The first xorshift step.</summary>
    private const int FirstShift = 13;

    /// <summary>The second xorshift step.</summary>
    private const int SecondShift = 17;

    /// <summary>The third xorshift step.</summary>
    private const int ThirdShift = 5;

    /// <summary>Gets generated images, palette sizes and dithers.</summary>
    private static Gen<QuantizeCase> Images { get; } =
        Gen.Select(Gen.Int[1, LargestSide], Gen.Int[1, LargestSide], Gen.UInt, Gen.Int[FewestColors, ImagePalette.MaximumCount], Gen.Int[0, LastDither], NewCase);

    /// <summary>Checks an image with fewer colours than the palette allows, each far from the others, comes back unchanged.</summary>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Reduce_FewSpacedColours_LeavesTheImageUnchanged(CancellationToken cancellationToken)
    {
        const int Side = 30;
        const int Colours = 12;
        using var frame = ImageFrame.Create(new(Side, Side));
        for (var pixel = 0; pixel < Side * Side; pixel++)
        {
            var shade = pixel % Colours;
            var word = new ImageColor((byte)(shade * Spacing), (byte)(byte.MaxValue - (shade * Spacing)), (byte)((shade * Spacing) >> 1), byte.MaxValue).PremultipliedWord;
            BinaryPrimitives.WriteUInt32LittleEndian(frame.Pixels[(pixel * PixelBytes)..], word);
        }

        var before = frame.Pixels.ToArray();
        var palette = ImageQuantize.Reduce(frame, Colours, ImageDither.None, cancellationToken);
        await Assert.That(palette.Count).IsEqualTo(Colours);
        await Assert.That(frame.Pixels.SequenceEqual(before)).IsTrue();
    }

    /// <summary>Checks error diffusion keeps a mid grey's average when mapped to black and white, where the nearest colour alone cannot.</summary>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Remap_GreyToBlackAndWhite_DiffusionKeepsTheAverage(CancellationToken cancellationToken)
    {
        const int Side = 64;
        const byte Grey = 0x64;
        const double Tolerance = 2;
        var palette = ImagePalette.Create([new(0, 0, 0, byte.MaxValue), new(byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue)], false);
        using var frame = ImageFrame.Create(new(Side, Side));
        for (var at = 0; at < frame.Pixels.Length; at += PixelBytes)
        {
            frame.Pixels.Slice(at, AlphaIndex).Fill(Grey);
            frame.Pixels[at + AlphaIndex] = byte.MaxValue;
        }

        ImageQuantize.Remap(frame, palette, ImageDither.FloydSteinberg, cancellationToken);
        var total = 0.0;
        for (var at = 0; at < frame.Pixels.Length; at += PixelBytes)
        {
            total += frame.Pixels[at];
        }

        await Assert.That(Math.Abs((total / (Side * Side)) - Grey)).IsLessThan(Tolerance);
    }

    /// <summary>Checks a photo-like image reduced to 256 colours encodes as GIF and decodes back the same.</summary>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Reduce_ThenGif_RoundTrips(CancellationToken cancellationToken)
    {
        const int Side = 40;
        using var frame = Pixels(new(Side, Side), 1, true);
        _ = ImageQuantize.Reduce(frame, ImagePalette.MaximumCount, ImageDither.FloydSteinberg, cancellationToken);
        using var encoded = new FrameBufferWriter(0);
        ImageFrameFiles.Encode(frame, ImageFileFormat.Gif, encoded, cancellationToken);
        using var decoded = ImageFrame.Decode(encoded.WrittenMemory, cancellationToken);
        await Assert.That(decoded.Pixels.SequenceEqual(frame.Pixels)).IsTrue();
    }

    /// <summary>Checks un-premultiplying by reciprocal gives the rounded quotient for every alpha and every valid channel value.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Straight_EveryAlphaAndValue_MatchesDivision()
    {
        var mismatches = 0;
        Span<byte> pixel = stackalloc byte[PixelBytes];
        for (var alpha = 1; alpha <= byte.MaxValue; alpha++)
        {
            for (var value = 0; value <= alpha; value++)
            {
                pixel.Fill((byte)value);
                var expected = Math.Min(byte.MaxValue, ((value * byte.MaxValue) + (alpha >> 1)) / alpha);
                mismatches += PaletteHistogram.Straight(pixel, alpha).Red == expected ? 0 : 1;
            }
        }

        await Assert.That(mismatches).IsEqualTo(0);
    }

    /// <summary>Checks the pruned search finds a colour as near as a search of every palette colour, for generated palettes.</summary>
    [Test]
    public void Nearest_GeneratedPalettes_MatchesAFullSearch() =>
        Gen.Select(Gen.UInt.Array[1, ImagePalette.MaximumCount - 1], Gen.UInt.Array[ImagePalette.MaximumCount], static (palette, colors) => new SearchCase(palette, colors))
            .Sample(SearchMatches, seed: "7jRk2Vb9qNs1", iter: Cases, threads: 1);

    /// <summary>Checks every generated image maps only to its palette's colours, or clear where the palette has a clear entry.</summary>
    [Test]
    public void Remap_GeneratedImages_UseOnlyPaletteColours() =>
        Images.Sample(UsesOnlyPalette, seed: "5cXw8Hm2pLe4", iter: Cases, threads: 1);

    /// <summary>Makes a generated case.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="seed">The pixels' seed.</param>
    /// <param name="colors">The palette size.</param>
    /// <param name="dither">The dither, as a number.</param>
    /// <returns>The case.</returns>
    private static QuantizeCase NewCase(int width, int height, uint seed, int colors, int dither) =>
        new(new(width, height), seed, colors, (ImageDither)dither);

    /// <summary>Searches a palette for each colour and compares with a full search from the colour's grid cell centre.</summary>
    /// <param name="words">The palette words and the colours searched for.</param>
    /// <returns>Whether every answer is as near as the full search's.</returns>
    private static bool SearchMatches(SearchCase words)
    {
        var palette = ImagePalette.Create(words.Palette.Select(ToColor).ToArray(), false);
        using var search = new PaletteSearch(palette);
        foreach (var color in words.Colors)
        {
            var red = Centre((byte)color);
            var green = Centre((byte)(color >> ChannelBits));
            var blue = Centre((byte)(color >> (ChannelBits + ChannelBits)));
            var found = search.Nearest((byte)color, (byte)(color >> ChannelBits), (byte)(color >> (ChannelBits + ChannelBits)));
            var best = palette.Colors.ToArray().Min(word => Distance(word, red, green, blue));
            if (Distance(found, red, green, blue) != best)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gets the opaque colour of a word.</summary>
    /// <param name="word">The word, red in the lowest byte.</param>
    /// <returns>The colour.</returns>
    private static ImageColor ToColor(uint word) =>
        new((byte)word, (byte)(word >> ChannelBits), (byte)(word >> (ChannelBits + ChannelBits)), byte.MaxValue);

    /// <summary>Gets the centre of a value's 4-level grid cell.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The centre.</returns>
    private static int Centre(int value) => (value & ~(CellWidth - 1)) + (CellWidth >> 1);

    /// <summary>Gets the squared distance from a palette word to a colour.</summary>
    /// <param name="word">The word.</param>
    /// <param name="red">The red value.</param>
    /// <param name="green">The green value.</param>
    /// <param name="blue">The blue value.</param>
    /// <returns>The squared distance.</returns>
    private static int Distance(uint word, int red, int green, int blue)
    {
        var dr = (byte)word - red;
        var dg = (byte)(word >> ChannelBits) - green;
        var db = (byte)(word >> (ChannelBits + ChannelBits)) - blue;
        return (dr * dr) + (dg * dg) + (db * db);
    }

    /// <summary>Reduces one image and checks every pixel.</summary>
    /// <param name="quantizeCase">The case.</param>
    /// <returns>Whether every pixel is a palette colour.</returns>
    private static bool UsesOnlyPalette(QuantizeCase quantizeCase)
    {
        using var frame = Pixels(quantizeCase.Size, quantizeCase.Seed, false);
        var palette = ImageQuantize.Reduce(frame, quantizeCase.Colors, quantizeCase.Dither, CancellationToken.None);
        if (palette.Count > quantizeCase.Colors)
        {
            return false;
        }

        var colors = new HashSet<uint>(palette.Colors.ToArray());
        if (palette.HasClear)
        {
            _ = colors.Add(0);
        }

        for (var at = 0; at < frame.Pixels.Length; at += PixelBytes)
        {
            if (!colors.Contains(BinaryPrimitives.ReadUInt32LittleEndian(frame.Pixels[at..])))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Makes a frame of valid premultiplied pixels from a seed.</summary>
    /// <param name="size">The size.</param>
    /// <param name="seed">The seed.</param>
    /// <param name="opaque">Whether every pixel is opaque.</param>
    /// <returns>The frame.</returns>
    private static ImageFrame Pixels(ImageSize size, uint seed, bool opaque)
    {
        var straight = new byte[size.RedGreenBlueAlphaByteCount];
        var state = seed | 1;
        for (var index = 0; index < straight.Length; index++)
        {
            state ^= state << FirstShift;
            state ^= state >> SecondShift;
            state ^= state << ThirdShift;
            straight[index] = opaque && (index & AlphaIndex) == AlphaIndex ? byte.MaxValue : (byte)state;
        }

        return ImageFrame.FromStraight(straight, size, CancellationToken.None);
    }

    /// <summary>A generated palette and the colours searched for in it.</summary>
    /// <param name="Palette">The palette words.</param>
    /// <param name="Colors">The colours.</param>
    private sealed record SearchCase(uint[] Palette, uint[] Colors);

    /// <summary>A generated reduction.</summary>
    /// <param name="Size">The image size.</param>
    /// <param name="Seed">The pixels' seed.</param>
    /// <param name="Colors">The palette size.</param>
    /// <param name="Dither">The dither.</param>
    private sealed record QuantizeCase(ImageSize Size, uint Seed, int Colors, ImageDither Dither);
}
