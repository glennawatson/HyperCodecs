// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks generated draws against a per-pixel reference, and generated invalid draws against the argument checks.</summary>
public sealed class ImageDrawingFuzzTests
{
    /// <summary>The largest generated image width.</summary>
    private const int WidthLimit = 41;

    /// <summary>The largest generated image height.</summary>
    private const int HeightLimit = 9;

    /// <summary>The most padding pixels at the end of a generated row.</summary>
    private const int PaddingLimit = 3;

    /// <summary>How far a generated target may start outside the frame.</summary>
    private const int Reach = 20;

    /// <summary>The largest generated target edge.</summary>
    private const int TargetLimit = 60;

    /// <summary>The number of generated cases.</summary>
    private const int Cases = 400;

    /// <summary>The longest generated row for the blend kernels.</summary>
    private const int RowLimit = 70;

    /// <summary>The bits in a byte.</summary>
    private const int ByteShift = 8;

    /// <summary>Checks that every drawn pixel matches the reference, and that every other byte keeps its value.</summary>
    /// <param name="cancellationToken">Cancels each draw.</param>
    [Test]
    public void Draw_GeneratedNearestDraws_MatchTheReference(CancellationToken cancellationToken) =>
        Generate(ImageSampling.Nearest).Sample(draw => CheckReference(draw, cancellationToken), seed: "0d7Kq2LzX1aA", iter: Cases, threads: 1);

    /// <summary>Checks that a clipped bilinear draw writes exactly the pixels an unclipped draw writes inside the clip.</summary>
    /// <param name="cancellationToken">Cancels each draw.</param>
    [Test]
    public void Draw_GeneratedBilinearDraws_ClipWithoutChangingPixels(CancellationToken cancellationToken) =>
        Generate(ImageSampling.Bilinear).Sample(draw => CheckClipping(draw, cancellationToken), seed: "1rWq8Uv0mZ3b", iter: Cases, threads: 1);

    /// <summary>Checks that arbitrary rectangles and modes either draw or throw an argument error, and never throw anything else.</summary>
    /// <param name="cancellationToken">Cancels each draw.</param>
    [Test]
    public void Draw_ArbitraryArguments_DrawOrRejectWithoutWriting(CancellationToken cancellationToken)
    {
        const int Low = -3;
        const int High = 12;
        var rectangles = Gen.Select(Gen.Int[Low, High], Gen.Int[Low, High], Gen.Int[Low, High], Gen.Int[Low, High], static (x, y, width, height) => new ImageRectangle(x, y, width, height));
        var cases = Gen.Select(rectangles, rectangles, rectangles, Gen.Int[Low, High], static (from, target, clip, mode) => new ArbitraryDraw(from, target, clip, mode));
        cases.Sample(draw => CheckArbitrary(draw, cancellationToken), seed: "2pLm5Rt9cQ4d", iter: Cases, threads: 1);
    }

    /// <summary>Checks the vector blend kernels against the per-pixel kernels on rows of every length up to several vectors.</summary>
    [Test]
    public void Blend_VectorRows_MatchTheScalarPixels() =>
        Gen.Select(Gen.Int[1, RowLimit], Gen.Int, Gen.Byte, static (length, seed, opacity) => new BlendRow(length, seed, opacity))
            .Sample(CheckKernels, seed: "3sNb7Yx2hW5e", iter: Cases, threads: 1);

    /// <summary>Makes generated draws that use one sampling mode.</summary>
    /// <param name="sampling">The sampling mode.</param>
    /// <returns>The generator.</returns>
    private static Gen<GeneratedDraw> Generate(ImageSampling sampling)
    {
        var layouts = Gen.Select(Gen.Int[1, WidthLimit], Gen.Int[1, HeightLimit], Gen.Int[0, PaddingLimit], static (width, height, padding) =>
            new ImageBufferLayout(new(width, height), (width + padding) * ImageSize.PixelBytes));
        var targets = Gen.Select(Gen.Int[-Reach, WidthLimit], Gen.Int[-Reach, HeightLimit], Gen.Int[0, TargetLimit], Gen.Int[0, TargetLimit], static (x, y, width, height) =>
            new ImageRectangle(x, y, width, height));
        var modes = Gen.Select(Gen.Int[0, (int)ImageBlendMode.Plus], Gen.Byte, Gen.Bool, static (blend, opacity, clipped) => new DrawModes((ImageBlendMode)blend, opacity, clipped));
        return Gen.Select(layouts, layouts, targets, targets, modes, Gen.Int, (source, destination, target, clip, draw, seed) =>
            new GeneratedDraw(source, destination, SourcePart(source.Size, seed), target, draw.Clipped ? clip : null, sampling, draw.Blend, draw.Opacity, seed));
    }

    /// <summary>Picks a part of the source from a seed.</summary>
    /// <param name="size">The source dimensions.</param>
    /// <param name="seed">The seed.</param>
    /// <returns>A rectangle inside the source.</returns>
    private static ImageRectangle SourcePart(ImageSize size, int seed)
    {
        var random = new SeededRandom(seed);
        var x = random.Next(size.Width);
        var y = random.Next(size.Height);
        return new(x, y, random.Next(1, size.Width - x + 1), random.Next(1, size.Height - y + 1));
    }

    /// <summary>Draws a generated case and compares every destination byte with the reference.</summary>
    /// <param name="draw">The case.</param>
    /// <param name="cancellationToken">Cancels the draw.</param>
    /// <returns>Whether every byte matches.</returns>
    private static bool CheckReference(GeneratedDraw draw, CancellationToken cancellationToken)
    {
        var (source, original) = Buffers(draw);
        var destination = original.ToArray();
        ImageDrawing.DrawPremultiplied(source, draw.Source, destination, draw.Destination, draw.Options, cancellationToken);
        var visible = Visible(draw);
        for (var offset = 0; offset < destination.Length; offset += ImageSize.PixelBytes)
        {
            var expected = ExpectedPixel(draw, visible, source, original, offset);
            if (MemoryMarshal.Read<uint>(destination.AsSpan(offset)) != expected)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Draws a case with and without its clip and compares the two frames.</summary>
    /// <param name="draw">The case.</param>
    /// <param name="cancellationToken">Cancels the draws.</param>
    /// <returns>Whether the clipped frame holds the unclipped pixels inside the clip and the original bytes outside it.</returns>
    private static bool CheckClipping(GeneratedDraw draw, CancellationToken cancellationToken)
    {
        var (source, original) = Buffers(draw);
        var clipped = original.ToArray();
        var whole = original.ToArray();
        ImageDrawing.DrawPremultiplied(source, draw.Source, clipped, draw.Destination, draw.Options, cancellationToken);
        ImageDrawing.DrawPremultiplied(source, draw.Source, whole, draw.Destination, draw.Options with { Clip = null }, cancellationToken);
        var visible = Visible(draw);
        for (var offset = 0; offset < clipped.Length; offset += ImageSize.PixelBytes)
        {
            var inside = Contains(visible, draw.Destination, offset);
            var expected = inside ? MemoryMarshal.Read<uint>(whole.AsSpan(offset)) : MemoryMarshal.Read<uint>(original.AsSpan(offset));
            if (MemoryMarshal.Read<uint>(clipped.AsSpan(offset)) != expected)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Draws arbitrary rectangles and modes into a small frame.</summary>
    /// <param name="draw">The arguments.</param>
    /// <param name="cancellationToken">Cancels the draw.</param>
    /// <returns>Whether the draw succeeded or threw an argument error without writing.</returns>
    private static bool CheckArbitrary(in ArbitraryDraw draw, CancellationToken cancellationToken)
    {
        const int Side = 5;
        const byte Marker = 0xA5;
        var layout = ImageBufferLayout.Packed(new(Side, Side));
        var source = new byte[Side * Side * ImageSize.PixelBytes];
        var destination = Enumerable.Repeat(Marker, source.Length).ToArray();
        var options = new ImageDrawOptions(draw.From, draw.Target, (ImageSampling)(draw.Mode & 1), (ImageBlendMode)draw.Mode) { Clip = draw.Clip };
        try
        {
            ImageDrawing.DrawPremultiplied(source, layout, destination, layout, options, cancellationToken);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return Array.TrueForAll(destination, static value => value == Marker);
        }
    }

    /// <summary>Runs each vector kernel on a generated row and compares it with the per-pixel kernel.</summary>
    /// <param name="row">The row length, seed and opacity.</param>
    /// <returns>Whether every kernel matches.</returns>
    private static bool CheckKernels(BlendRow row)
    {
        var random = new SeededRandom(row.Seed);
        var source = new uint[row.Length];
        var destination = new uint[row.Length];
        random.NextBytes(MemoryMarshal.AsBytes(source.AsSpan()));
        random.NextBytes(MemoryMarshal.AsBytes(destination.AsSpan()));

        // Some opaque and some clear pixels reach the vector loop's shortcuts.
        source[0] |= 0xFF000000;
        source[^1] = 0;
        var over = destination.ToArray();
        var add = destination.ToArray();
        var scaled = source.ToArray();
        PremultipliedBlend.Over(over, source);
        PremultipliedBlend.Add(add, source);
        PremultipliedBlend.Scale(scaled, row.Opacity);
        for (var index = 0; index < row.Length; index++)
        {
            if (over[index] != PremultipliedBlend.OverPixel(source[index], destination[index])
                || add[index] != PremultipliedBlend.AddPixel(source[index], destination[index])
                || scaled[index] != PremultipliedBlend.ScalePixel(source[index], row.Opacity))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Fills a generated case's source and destination with seeded bytes.</summary>
    /// <param name="draw">The case.</param>
    /// <returns>The source and the destination before the draw.</returns>
    private static DrawBuffers Buffers(GeneratedDraw draw)
    {
        var random = new SeededRandom(draw.Seed);
        var source = new byte[draw.Source.Stride * draw.Source.Size.Height];
        var destination = new byte[draw.Destination.Stride * draw.Destination.Size.Height];
        random.NextBytes(source);
        random.NextBytes(destination);
        return new(source, destination);
    }

    /// <summary>Finds the destination pixels a draw writes.</summary>
    /// <param name="draw">The case.</param>
    /// <returns>The visible rectangle.</returns>
    private static ImageRectangle Visible(GeneratedDraw draw)
    {
        var target = draw.Target;
        var clip = draw.Clip ?? ImageRectangle.Cover(draw.Destination.Size);
        var left = Math.Max(Math.Max(target.X, clip.X), 0);
        var top = Math.Max(Math.Max(target.Y, clip.Y), 0);
        var right = Math.Min(Math.Min(target.X + target.Width, clip.X + clip.Width), draw.Destination.Size.Width);
        var bottom = Math.Min(Math.Min(target.Y + target.Height, clip.Y + clip.Height), draw.Destination.Size.Height);
        return new(left, top, Math.Max(right - left, 0), Math.Max(bottom - top, 0));
    }

    /// <summary>Checks whether a byte offset is the start of a pixel inside a rectangle.</summary>
    /// <param name="visible">The rectangle.</param>
    /// <param name="layout">The destination layout.</param>
    /// <param name="offset">The byte offset.</param>
    /// <returns>Whether the offset is inside.</returns>
    private static bool Contains(ImageRectangle visible, ImageBufferLayout layout, int offset)
    {
        var y = offset / layout.Stride;
        var x = (offset % layout.Stride) / ImageSize.PixelBytes;
        return x >= visible.X && x < visible.X + visible.Width && y >= visible.Y && y < visible.Y + visible.Height;
    }

    /// <summary>Computes the pixel a nearest-sampled draw leaves at a destination offset.</summary>
    /// <param name="draw">The case.</param>
    /// <param name="visible">The visible rectangle.</param>
    /// <param name="source">The source bytes.</param>
    /// <param name="original">The destination before the draw.</param>
    /// <param name="offset">The destination byte offset.</param>
    /// <returns>The expected pixel.</returns>
    private static uint ExpectedPixel(GeneratedDraw draw, ImageRectangle visible, byte[] source, byte[] original, int offset)
    {
        var under = MemoryMarshal.Read<uint>(original.AsSpan(offset));
        if (!Contains(visible, draw.Destination, offset))
        {
            return under;
        }

        var x = (offset % draw.Destination.Stride) / ImageSize.PixelBytes;
        var y = offset / draw.Destination.Stride;
        var sourceX = draw.From.X + Nearest(x - draw.Target.X, draw.From.Width, draw.Target.Width);
        var sourceY = draw.From.Y + Nearest(y - draw.Target.Y, draw.From.Height, draw.Target.Height);
        var drawn = MemoryMarshal.Read<uint>(source.AsSpan((sourceY * draw.Source.Stride) + (sourceX * ImageSize.PixelBytes)));
        return Combine(Scale(drawn, draw.Opacity), under, draw.Blend);
    }

    /// <summary>Maps a destination offset to the source pixel whose centre is nearest.</summary>
    /// <param name="offset">The offset from the target edge.</param>
    /// <param name="input">The source length.</param>
    /// <param name="output">The target length.</param>
    /// <returns>The offset from the source part's edge.</returns>
    private static int Nearest(int offset, int input, int output)
    {
        const long Twice = 2;
        return (int)((((Twice * offset) + 1) * input) / (Twice * output));
    }

    /// <summary>Scales each channel of a pixel by an opacity out of 255.</summary>
    /// <param name="pixel">The pixel.</param>
    /// <param name="opacity">The opacity.</param>
    /// <returns>The scaled pixel.</returns>
    private static uint Scale(uint pixel, byte opacity) =>
        opacity == byte.MaxValue ? pixel : MapChannels(pixel, 0, (channel, _) => DivideBy255(channel * opacity));

    /// <summary>Combines a drawn pixel with the pixel under it.</summary>
    /// <param name="drawn">The drawn pixel.</param>
    /// <param name="under">The pixel under it.</param>
    /// <param name="blend">The blend mode.</param>
    /// <returns>The combined pixel.</returns>
    private static uint Combine(uint drawn, uint under, ImageBlendMode blend)
    {
        var inverse = byte.MaxValue - (int)(drawn >> (ByteShift * (ImageSize.PixelBytes - 1)));
        return blend switch
        {
            ImageBlendMode.Source => drawn,
            ImageBlendMode.SourceOver => MapChannels(drawn, under, (top, bottom) => Math.Min(byte.MaxValue, top + DivideBy255(bottom * inverse))),
            _ => MapChannels(drawn, under, static (top, bottom) => Math.Min(byte.MaxValue, top + bottom)),
        };
    }

    /// <summary>Applies a function to each pair of channels of two pixels.</summary>
    /// <param name="first">The first pixel.</param>
    /// <param name="second">The second pixel.</param>
    /// <param name="channel">Combines a pair of channels.</param>
    /// <returns>The resulting pixel.</returns>
    private static uint MapChannels(uint first, uint second, Func<int, int, int> channel)
    {
        var result = 0U;
        for (var shift = 0; shift < ImageSize.PixelBytes * ByteShift; shift += ByteShift)
        {
            result |= (uint)channel((int)((first >> shift) & byte.MaxValue), (int)((second >> shift) & byte.MaxValue)) << shift;
        }

        return result;
    }

    /// <summary>Divides a product of two channel values by 255, rounding to nearest.</summary>
    /// <param name="product">The product.</param>
    /// <returns>The quotient.</returns>
    private static int DivideBy255(int product) => (int)Math.Round(product / (double)byte.MaxValue, MidpointRounding.AwayFromZero);

    /// <summary>The generated blend settings of a draw.</summary>
    /// <param name="Blend">The blend mode.</param>
    /// <param name="Opacity">The opacity.</param>
    /// <param name="Clipped">Whether the draw has a clip.</param>
    private readonly record struct DrawModes(ImageBlendMode Blend, byte Opacity, bool Clipped);

    /// <summary>Arbitrary draw arguments, valid or not.</summary>
    /// <param name="From">The source part.</param>
    /// <param name="Target">The target rectangle.</param>
    /// <param name="Clip">The clip.</param>
    /// <param name="Mode">The value used for both the sampling and the blend mode.</param>
    private readonly record struct ArbitraryDraw(ImageRectangle From, ImageRectangle Target, ImageRectangle Clip, int Mode);

    /// <summary>A generated row for the blend kernels.</summary>
    /// <param name="Length">The number of pixels.</param>
    /// <param name="Seed">The seed for the pixel bytes.</param>
    /// <param name="Opacity">The opacity for the scale kernel.</param>
    private readonly record struct BlendRow(int Length, int Seed, byte Opacity);

    /// <summary>A generated draw.</summary>
    /// <param name="Source">The source layout.</param>
    /// <param name="Destination">The destination layout.</param>
    /// <param name="From">The source part.</param>
    /// <param name="Target">The target rectangle.</param>
    /// <param name="Clip">The clip, if any.</param>
    /// <param name="Sampling">The sampling mode.</param>
    /// <param name="Blend">The blend mode.</param>
    /// <param name="Opacity">The opacity.</param>
    /// <param name="Seed">The seed for the pixel bytes.</param>
    private sealed record GeneratedDraw(
        ImageBufferLayout Source,
        ImageBufferLayout Destination,
        ImageRectangle From,
        ImageRectangle Target,
        ImageRectangle? Clip,
        ImageSampling Sampling,
        ImageBlendMode Blend,
        byte Opacity,
        int Seed)
    {
        /// <summary>Gets the draw options.</summary>
        internal ImageDrawOptions Options => new(From, Target, Sampling, Blend) { Clip = Clip, Opacity = Opacity };
    }

    /// <summary>A source and a destination filled for a draw.</summary>
    /// <param name="Source">The source bytes.</param>
    /// <param name="Destination">The destination bytes before the draw.</param>
    private sealed record DrawBuffers(byte[] Source, byte[] Destination);
}
