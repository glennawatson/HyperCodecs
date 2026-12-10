// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks fills on generated rows, colours and rectangles.</summary>
public sealed class ImageFillFuzzTests
{
    /// <summary>The generated cases per property.</summary>
    private const int Cases = 400;

    /// <summary>The longest generated row in pixels.</summary>
    private const int PixelLimit = 70;

    /// <summary>The largest generated buffer side.</summary>
    private const int SideLimit = 24;

    /// <summary>How far a generated rectangle may start outside the buffer.</summary>
    private const int Reach = 30;

    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>The index of the alpha byte.</summary>
    private const int AlphaIndex = 3;

    /// <summary>The largest blend mode value.</summary>
    private const int LastBlend = (int)ImageBlendMode.Plus;

    /// <summary>Checks every vector width fills a generated row the same way as the scalar code.</summary>
    [Test]
    public void FillRows_GeneratedRows_EveryPathWritesTheSameBytes() =>
        Gen.Select(
                Gen.Int[1, PixelLimit],
                Gen.Int,
                Gen.UInt,
                Gen.Int[0, LastBlend],
                static (length, seed, word, blend) => new RowCase(length, seed, word, (ImageBlendMode)blend))
            .Sample(CheckPaths, seed: "8xDt5Ua2iV0j", iter: Cases, threads: 1);

    /// <summary>Checks a generated rectangle changes exactly the pixels inside both it and the buffer.</summary>
    [Test]
    public void Fill_GeneratedRectangles_ChangeOnlyTheInsidePixels()
    {
        var offset = Gen.Int[-Reach, Reach];
        var rectangles = Gen.Select(offset, offset, offset, offset, static (x, y, width, height) => new ImageRectangle(x, y, width, height));
        Gen.Select(Gen.Int[1, SideLimit], Gen.Int[1, SideLimit], rectangles, Gen.Int, static (width, height, area, seed) => new AreaCase(new(width, height), area, seed))
            .Sample(CheckArea, seed: "9yEu6Vb3jW1k", iter: Cases, threads: 1);
    }

    /// <summary>Fills a generated row with every path and requires identical bytes.</summary>
    /// <param name="rowCase">The case.</param>
    /// <returns>Whether every path matches the scalar one.</returns>
    private static bool CheckPaths(RowCase rowCase)
    {
        Span<byte> colour = stackalloc byte[PixelBytes];
        MemoryMarshal.Write(colour, rowCase.Word);
        var mode = FillRows.Choose(rowCase.Blend, colour[AlphaIndex]);
        var scalar = Row(rowCase);
        var narrow = Row(rowCase);
        var wide = Row(rowCase);
        FillRows.Apply(mode, MemoryMarshal.Cast<byte, uint>(scalar.AsSpan()), rowCase.Word, wide: false, narrow: false);
        FillRows.Apply(mode, MemoryMarshal.Cast<byte, uint>(narrow.AsSpan()), rowCase.Word, wide: false, Vector128.IsHardwareAccelerated);
        FillRows.Apply(mode, MemoryMarshal.Cast<byte, uint>(wide.AsSpan()), rowCase.Word, Vector256.IsHardwareAccelerated, Vector128.IsHardwareAccelerated);
        return narrow.AsSpan().SequenceEqual(scalar) && wide.AsSpan().SequenceEqual(scalar);
    }

    /// <summary>Builds a random row for a case.</summary>
    /// <param name="rowCase">The case.</param>
    /// <returns>The row bytes.</returns>
    private static byte[] Row(RowCase rowCase)
    {
        var row = new byte[rowCase.Length * PixelBytes];
        new SeededRandom(rowCase.Seed).NextBytes(row);
        return row;
    }

    /// <summary>Fills a generated rectangle and compares every byte with a per-pixel reference.</summary>
    /// <param name="areaCase">The case.</param>
    /// <returns>Whether only the pixels inside the rectangle and the buffer changed.</returns>
    private static bool CheckArea(AreaCase areaCase)
    {
        var (size, area, seed) = areaCase;
        var pixels = new byte[size.Width * size.Height * PixelBytes];
        new SeededRandom(seed).NextBytes(pixels);
        var expected = pixels.ToArray();
        var color = new ImageColor(1, 1, 1, byte.MaxValue);
        ImageFill.Fill(pixels, ImageBufferLayout.Packed(size), area, color, ImageBlendMode.Source, CancellationToken.None);
        for (var y = 0; y < size.Height; y++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                if ((long)x >= area.X && (long)x < (long)area.X + area.Width && (long)y >= area.Y && (long)y < (long)area.Y + area.Height)
                {
                    MemoryMarshal.Write(expected.AsSpan(((y * size.Width) + x) * PixelBytes), color.PremultipliedWord);
                }
            }
        }

        return pixels.AsSpan().SequenceEqual(expected);
    }

    /// <summary>A generated row fill.</summary>
    /// <param name="Length">The pixels in the row.</param>
    /// <param name="Seed">The seed of the row's bytes.</param>
    /// <param name="Word">The premultiplied colour word, which need not be a valid premultiplied colour.</param>
    /// <param name="Blend">The blend mode.</param>
    private sealed record RowCase(int Length, int Seed, uint Word, ImageBlendMode Blend);

    /// <summary>A generated rectangle fill.</summary>
    /// <param name="Size">The buffer size.</param>
    /// <param name="Area">The rectangle.</param>
    /// <param name="Seed">The seed of the buffer's bytes.</param>
    private sealed record AreaCase(ImageSize Size, ImageRectangle Area, int Seed);
}
