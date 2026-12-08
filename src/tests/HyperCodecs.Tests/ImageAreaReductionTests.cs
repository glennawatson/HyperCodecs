// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks power-of-two image reduction, including partial blocks and transparent pixels.</summary>
public sealed class ImageAreaReductionTests
{
    /// <summary>Checks that a partial edge uses only the samples that exist.</summary>
    /// <param name="cancellationToken">Cancels reduction.</param>
    /// <returns>A task that completes after checking the output and unused bytes.</returns>
    [Test]
    public async Task Coverage_ClipsRightAndBottomBlocks(CancellationToken cancellationToken)
    {
        const int Side = 3;
        const int ReducedSide = 2;
        var size = new ImageSize(Side, Side);
        byte[] pixels = [0, 64, 255, 128, 255, 0, 11, 33, 77];
        byte[] destination = [0, 0, 0, 0, 123];
        byte[] expected = [112, 128, 22, 77, 123];
        ImageEdits.ReduceArea(pixels, size, 1, ImageAreaLayout.Coverage8, destination, cancellationToken);

        await Assert.That(ImageEdits.GetAreaReducedSize(size, 1, ImageAreaLayout.Coverage8)).IsEqualTo(new(ReducedSide, ReducedSide));
        await Assert.That(destination.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks sRGB gray averaging in linear light.</summary>
    /// <param name="cancellationToken">Cancels reduction.</param>
    /// <returns>A task that completes after checking the gray sample.</returns>
    [Test]
    public async Task Gray_DecodesTransferBeforeAveraging(CancellationToken cancellationToken)
    {
        const int Width = 2;
        const byte MiddleGray = 188;
        var result = new byte[1];
        ImageEdits.ReduceArea([0, byte.MaxValue], new(Width, 1), 1, ImageAreaLayout.Gray8, result, cancellationToken);
        await Assert.That(result[0]).IsEqualTo(MiddleGray);
    }

    /// <summary>Checks the owned RGBA result and preservation of the source on an identity edit.</summary>
    /// <param name="cancellationToken">Cancels reduction.</param>
    /// <returns>A task that completes after checking both results.</returns>
    [Test]
    public async Task RedGreenBlueAlpha_IgnoresHiddenColorAndKeepsIdentity(CancellationToken cancellationToken)
    {
        const int Width = 2;
        byte[] pixels = [255, 0, 0, 255, 0, 0, 255, 0];
        byte[] expected = [255, 0, 0, 128];
        var source = RedGreenBlueAlphaImage.CopyFrom(new(Width, 1), pixels, cancellationToken);
        var reduced = ImageEdits.ReduceArea(source, 1, cancellationToken);

        await Assert.That(ReferenceEquals(source, ImageEdits.ReduceArea(source, 0, cancellationToken))).IsTrue();
        await Assert.That(reduced.Size).IsEqualTo(new(1, 1));
        await Assert.That(reduced.Pixels.Span.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks byte order and restored premultiplication after averaging.</summary>
    /// <param name="cancellationToken">Cancels reduction.</param>
    /// <returns>A task that completes after checking the packed bytes.</returns>
    [Test]
    public async Task PremultipliedBlueGreenRedAlpha_ReducesColorAndCoverage(CancellationToken cancellationToken)
    {
        const int Width = 2;
        byte[] source = [0, 0, 255, 255, 200, 100, 50, 0];
        byte[] expected = [0, 0, 128, 128];
        var destination = new byte[ImageSize.PixelBytes];
        ImageEdits.ReduceArea(source, new(Width, 1), 1, ImageAreaLayout.PremultipliedBlueGreenRedAlpha8, destination, cancellationToken);
        await Assert.That(destination.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks validation before writing and allows an overlapping identity copy.</summary>
    /// <param name="cancellationToken">Cancels reduction.</param>
    /// <returns>A task that completes after checking argument and copy behavior.</returns>
    [Test]
    public async Task PackedArea_ValidatesBuffersAndAllowsIdentityCopy(CancellationToken cancellationToken)
    {
        const int Width = 2;
        const byte First = 91;
        const byte Second = 33;
        var size = new ImageSize(Width, 1);
        byte[] pixels = [First, Second];
        var destination = new byte[Width];
        await Assert.That(() => ImageEdits.ReduceArea(pixels.AsSpan(1), size, 1, ImageAreaLayout.Gray8, destination, cancellationToken))
            .Throws<ArgumentOutOfRangeException>().WithMessageContaining(nameof(pixels));
        await Assert.That(() => ImageEdits.ReduceArea(pixels, size, 0, ImageAreaLayout.Gray8, destination.AsSpan(1), cancellationToken))
            .Throws<ArgumentOutOfRangeException>().WithMessageContaining(nameof(destination));
        await Assert.That(() => ImageEdits.ReduceArea(pixels, size, 1, ImageAreaLayout.Gray8, pixels, cancellationToken))
            .Throws<ArgumentOutOfRangeException>().WithMessageContaining(nameof(destination));
        ImageEdits.ReduceArea(pixels, size, 0, ImageAreaLayout.Gray8, pixels, cancellationToken);
        await Assert.That(pixels.AsSpan().SequenceEqual([First, Second])).IsTrue();
    }

    /// <summary>Rejects invalid geometry and honours cancellation without writing.</summary>
    /// <returns>A task that completes after checking validation and cancellation.</returns>
    [Test]
    public async Task Area_ValidatesGeometryAndCancellation()
    {
        const int InvalidLevel = 31;
        const ImageAreaLayout InvalidLayout = (ImageAreaLayout)(-1);
        await Assert.That(static () => ImageEdits.GetAreaReducedSize(new(1, 1), -1, ImageAreaLayout.Gray8)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ImageEdits.GetAreaReducedSize(new(1, 1), InvalidLevel, ImageAreaLayout.Gray8)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ImageEdits.GetAreaReducedSize(default, 1, ImageAreaLayout.Gray8)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ImageEdits.GetAreaReducedSize(new(int.MaxValue, 1), 1, ImageAreaLayout.RedGreenBlueAlpha8)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ImageEdits.GetAreaReducedSize(new(1, 1), 1, InvalidLayout)).Throws<ArgumentOutOfRangeException>();
        var stop = new CancellationToken(canceled: true);
        byte[] destination = [byte.MaxValue];
        await Assert.That(() => ImageEdits.ReduceArea([0], new(1, 1), 0, ImageAreaLayout.Coverage8, destination, stop)).Throws<OperationCanceledException>();
        await Assert.That(destination[0]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Checks that coverage below half a byte yields transparent black.</summary>
    /// <param name="cancellationToken">Cancels reduction.</param>
    /// <returns>A task that completes after checking the four zero output bytes.</returns>
    [Test]
    public async Task RedGreenBlueAlpha_AlphaRoundsToZero(CancellationToken cancellationToken)
    {
        const int Width = 3;
        const int Levels = 2;
        byte[] pixels = [255, 33, 127, 1, 0, 0, 0, 0, 255, 255, 255, 0];
        byte[] destination = [1, 1, 1, 1];
        ImageEdits.ReduceArea(pixels, new(Width, 1), Levels, ImageAreaLayout.RedGreenBlueAlpha8, destination, cancellationToken);
        await Assert.That(destination.AsSpan().SequenceEqual(new byte[ImageSize.PixelBytes])).IsTrue();
    }

    /// <summary>Checks that wide rows keep their sums and stride across cancellation batches.</summary>
    /// <param name="cancellationToken">Cancels reduction.</param>
    /// <returns>A task that completes after checking both row contributions.</returns>
    [Test]
    public async Task Coverage_WideBlockAccumulatesBatches(CancellationToken cancellationToken)
    {
        const int Width = 32_771;
        const int Height = 2;
        const int Levels = 16;
        const byte Average = 128;
        var pixels = new byte[Width * Height];
        pixels.AsSpan(Width).Fill(byte.MaxValue);
        var destination = new byte[1];
        ImageEdits.ReduceArea(pixels, new(Width, Height), Levels, ImageAreaLayout.Coverage8, destination, cancellationToken);
        await Assert.That(destination[0]).IsEqualTo(Average);
    }

    /// <summary>Checks SIMD coverage and its scalar tail against an integer reference.</summary>
    /// <param name="cancellationToken">Cancels generated cases.</param>
    [Test]
    public void Coverage_GeneratedRowsMatchExactAverage(CancellationToken cancellationToken)
    {
        const int MaximumWidth = 257;
        const int Levels = 9;
        const int Samples = 96;
        Gen.Byte.Array[1, MaximumWidth].Sample(
            pixels =>
            {
                Span<byte> reduced = stackalloc byte[1];
                ImageEdits.ReduceArea(pixels, new(pixels.Length, 1), Levels, ImageAreaLayout.Coverage8, reduced, cancellationToken);
                var sum = 0;
                foreach (var pixel in pixels)
                {
                    sum += pixel;
                }

                return reduced[0] == (sum + (pixels.Length >> 1)) / pixels.Length;
            },
            iter: Samples,
            threads: 1);
    }

    /// <summary>Checks packed halving for odd widths and a final unpaired row.</summary>
    /// <param name="cancellationToken">Cancels generated cases.</param>
    [Test]
    public void Coverage_HalfRowsMatchExactAverage(CancellationToken cancellationToken)
    {
        const int MaximumWidth = 257;
        const int Samples = 96;
        Gen.Byte.Array[1, MaximumWidth].Sample(row => CheckHalfRows(row, cancellationToken), iter: Samples, threads: 1);
    }

    /// <summary>Compares full, right-edge, and bottom-edge blocks with a direct calculation.</summary>
    /// <param name="first">The generated first source row.</param>
    /// <param name="cancellationToken">Cancels reduction.</param>
    /// <returns>Whether all output samples match the expected means.</returns>
    private static bool CheckHalfRows(ReadOnlySpan<byte> first, CancellationToken cancellationToken)
    {
        const int SourceHeight = 3;
        const int Pair = 2;
        var pixels = new byte[first.Length * SourceHeight];
        first.CopyTo(pixels);
        first.CopyTo(pixels.AsSpan(first.Length * Pair));
        var input = new ImageSize(first.Length, SourceHeight);
        var size = ImageEdits.GetAreaReducedSize(input, 1, ImageAreaLayout.Coverage8);
        var reduced = new byte[size.Width * size.Height];
        ImageEdits.ReduceArea(pixels, input, 1, ImageAreaLayout.Coverage8, reduced, cancellationToken);
        for (var x = 0; x < size.Width; x++)
        {
            var left = x * Pair;
            var right = Math.Min(left + 1, first.Length - 1);
            var sum = first[left] + first[right];
            if (reduced[x] != (sum + Pair) / (Pair * Pair) || reduced[size.Width + x] != (sum + 1) / Pair)
            {
                return false;
            }
        }

        return true;
    }
}
