// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks finding and cutting away a uniform border.</summary>
public sealed class ImageTrimTests
{
    /// <summary>The generated frames.</summary>
    private const int Cases = 1_500;

    /// <summary>The largest generated side, wide enough to reach the vector path from both ends.</summary>
    private const int LargestSide = 45;

    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>The largest generated tolerance.</summary>
    private const int LargestTolerance = 8;

    /// <summary>The background.</summary>
    private static readonly ImageColor White = new(byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue);

    /// <summary>Checks two marks inside a border give the rectangle that holds both.</summary>
    /// <param name="cancellationToken">Cancels the search.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FindContent_TwoMarks_GivesTheirBounds(CancellationToken cancellationToken)
    {
        const int Width = 6;
        const int Height = 5;
        const int MarkRow = 3;
        const int OtherColumn = 4;
        const int MarkColumn = 2;
        using var frame = ImageFrame.Create(new(Width, Height));
        ImageFill.Fill(frame, ImageRectangle.Cover(frame.Size), White, ImageBlendMode.Source, cancellationToken);
        ImageFill.Fill(frame, new(MarkColumn, MarkRow, 1, 1), new(byte.MaxValue, 0, 0, byte.MaxValue), ImageBlendMode.Source, cancellationToken);
        ImageFill.Fill(frame, new(OtherColumn, 1, 1, 1), new(byte.MaxValue, 0, 0, byte.MaxValue), ImageBlendMode.Source, cancellationToken);
        await Assert.That(ImageTrim.FindContent(frame, White, 0, cancellationToken)).IsEqualTo(new(MarkColumn, 1, MarkRow, MarkRow));
        using var trimmed = ImageTrim.Trim(frame, White, 0, cancellationToken);
        await Assert.That(trimmed!.Size).IsEqualTo(new(MarkRow, MarkRow));
    }

    /// <summary>Checks a frame of only background has no content.</summary>
    /// <param name="cancellationToken">Cancels the search.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Trim_AllBackground_GivesNull(CancellationToken cancellationToken)
    {
        using var frame = ImageFrame.Create(new(LargestSide, 1));
        await Assert.That(ImageTrim.Trim(frame, default, 0, cancellationToken)).IsNull();
    }

    /// <summary>Checks every generated frame's content matches a plain scan of every pixel.</summary>
    [Test]
    public void FindContent_GeneratedFrames_MatchAPlainScan() =>
        Gen.Select(Gen.Int[1, LargestSide], Gen.Int[1, LargestSide], Gen.Int[0, LargestTolerance], Gen.Int, NewCase)
            .Sample(MatchesPlainScan, seed: "7hWq3Lp0kRtz", iter: Cases, threads: 1);

    /// <summary>Makes a generated frame.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="tolerance">The tolerance.</param>
    /// <param name="seed">The seed of the marks.</param>
    /// <returns>The case.</returns>
    private static TrimCase NewCase(int width, int height, int tolerance, int seed) => new(new(width, height), (byte)tolerance, seed);

    /// <summary>Compares the search with a plain scan for one generated frame.</summary>
    /// <param name="trim">The generated frame.</param>
    /// <returns>Whether they agree.</returns>
    private static bool MatchesPlainScan(TrimCase trim)
    {
        var (size, tolerance, seed) = trim;
        var pixels = Marked(size, seed);
        return ImageTrim.FindContent(pixels, ImageBufferLayout.Packed(size), White, tolerance, CancellationToken.None) == Reference(pixels, size, tolerance);
    }

    /// <summary>Makes a white frame with a few marks, some within a small tolerance of white.</summary>
    /// <param name="size">The size.</param>
    /// <param name="seed">The seed.</param>
    /// <returns>The pixels.</returns>
    private static byte[] Marked(ImageSize size, int seed)
    {
        const int Marks = 3;
        const int NearWhite = 0xF8;
        var random = new SeededRandom(seed);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        pixels.AsSpan().Fill(byte.MaxValue);
        for (var mark = random.Next(Marks + 1); mark > 0; mark--)
        {
            var at = random.Next(size.Width * size.Height) * PixelBytes;
            pixels[at + random.Next(PixelBytes)] = (byte)random.Next(NearWhite, byte.MaxValue);
        }

        return pixels;
    }

    /// <summary>Scans every pixel for the bounds of those outside the tolerance.</summary>
    /// <param name="pixels">The pixels.</param>
    /// <param name="size">The size.</param>
    /// <param name="tolerance">The tolerance.</param>
    /// <returns>The bounds, empty when there are none.</returns>
    private static ImageRectangle Reference(byte[] pixels, ImageSize size, byte tolerance)
    {
        var left = int.MaxValue;
        var top = int.MaxValue;
        var right = -1;
        var bottom = -1;
        for (var y = 0; y < size.Height; y++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                if (!pixels.AsSpan(((y * size.Width) + x) * PixelBytes, PixelBytes).ContainsAnyExceptInRange((byte)(byte.MaxValue - tolerance), byte.MaxValue))
                {
                    continue;
                }

                left = Math.Min(left, x);
                top = Math.Min(top, y);
                right = Math.Max(right, x);
                bottom = Math.Max(bottom, y);
            }
        }

        return right < 0 ? default : new(left, top, right - left + 1, bottom - top + 1);
    }

    /// <summary>A generated frame.</summary>
    /// <param name="Size">The size.</param>
    /// <param name="Tolerance">The tolerance.</param>
    /// <param name="Seed">The seed of the marks.</param>
    private sealed record TrimCase(ImageSize Size, byte Tolerance, int Seed);
}
