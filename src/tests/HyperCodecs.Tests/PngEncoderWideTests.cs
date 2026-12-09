// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Tests;

/// <summary>Checks that PNG writing preserves all sixteen sample bits.</summary>
public sealed class PngEncoderWideTests
{
    /// <summary>Checks block cuts, odd strides, and endian conversion in dense and sparse passes.</summary>
    /// <param name="layout">The source channel order.</param>
    /// <param name="width">A width large enough for a sparse pass to cross a filter block.</param>
    /// <param name="cancellationToken">Cancels writing and PNG verification.</param>
    /// <returns>A task that completes after checking both scan orders.</returns>
    [Test]
    [Arguments(Png16BitLayout.Gray, 16_401)]
    [Arguments(Png16BitLayout.GrayAlpha, 8_203)]
    [Arguments(Png16BitLayout.RedGreenBlue, 5_503)]
    [Arguments(Png16BitLayout.RedGreenBlueAlpha, 4_127)]
    public async Task Encode16_WidePaddedRows_PreservesEveryWord(Png16BitLayout layout, int width, CancellationToken cancellationToken)
    {
        const int Height = 17;
        var sample = Create(new(width, Height), layout, pad: 0xD, seed: 0xABCD);
        await Assert.That(Matches(sample, interlaced: false, cancellationToken)).IsTrue();
        await Assert.That(Matches(sample, interlaced: true, cancellationToken)).IsTrue();
    }

    /// <summary>Checks small generated images, including empty passes and arbitrary low sample bytes.</summary>
    /// <param name="interlaced">Whether to write Adam7 passes.</param>
    /// <param name="cancellationToken">Cancels generation and encoding.</param>
    /// <returns>A task that completes after all generated cases are checked.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Encode16_GeneratedRasters_MatchesWireSamples(bool interlaced, CancellationToken cancellationToken)
    {
        const int Iterations = 96;
        const int MaximumSide = 41;
        const int MaximumPad = 15;
        var sizes = Gen.Select(Gen.Int[1, MaximumSide], Gen.Int[1, MaximumSide], static (width, height) => new ImageSize(width, height));
        var layouts = Gen.Int[(int)Png16BitLayout.Gray, (int)Png16BitLayout.RedGreenBlueAlpha].Select(static value => (Png16BitLayout)value);
        var tested = 0;
        Gen.Select(sizes, layouts, Gen.Int[0, MaximumPad], Gen.Int, Create).Sample(
            sample =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                tested++;
                return Matches(sample, interlaced, cancellationToken);
            },
            seed: "0000007mYRGG",
            iter: Iterations,
            threads: 1);
        await Assert.That(tested).IsGreaterThanOrEqualTo(Iterations);
    }

    /// <summary>Rejects an invalid shape or layout before making any writes.</summary>
    /// <param name="stride">The row distance in samples.</param>
    /// <param name="layout">The specified input format.</param>
    /// <param name="height">The image height.</param>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <returns>A task that completes when the error is checked.</returns>
    [Test]
    [Arguments(3, Png16BitLayout.RedGreenBlueAlpha, 1)]
    [Arguments(4, Png16BitLayout.RedGreenBlueAlpha, 2)]
    [Arguments(4, (Png16BitLayout)int.MaxValue, 1)]
    [Arguments(int.MaxValue, Png16BitLayout.Gray, 1)]
    public async Task Encode16_InvalidLayoutOrStride_DoesNotWrite(int stride, Png16BitLayout layout, int height, CancellationToken cancellationToken)
    {
        var destination = new ArrayBufferWriter<byte>();
        await Assert.That(() => PngEncoder.Encode16([1, 1, 1, 1], new(1, height), stride, layout, interlaced: false, destination, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Builds a strided raster with no padding after the last row.</summary>
    /// <param name="size">The image dimensions.</param>
    /// <param name="layout">The sample order.</param>
    /// <param name="pad">The number of padding words.</param>
    /// <param name="seed">The generator seed.</param>
    /// <returns>The raster to encode.</returns>
    private static WideSample Create(ImageSize size, Png16BitLayout layout, int pad, int seed)
    {
        const int RedGreenBlueChannels = 3;
        var channels = layout switch
        {
            Png16BitLayout.Gray => 1,
            Png16BitLayout.GrayAlpha => sizeof(ushort),
            Png16BitLayout.RedGreenBlue => RedGreenBlueChannels,
            _ => ImageSize.PixelBytes,
        };
        var stride = (size.Width * channels) + pad;
        var words = new ushort[((size.Height - 1) * stride) + (size.Width * channels)];
        var random = new SeededRandom(seed);
        for (var index = 0; index < words.Length; index++)
        {
            words[index] = (ushort)random.Next(ushort.MaxValue + 1);
        }

        return new(size, layout, stride, channels, words);
    }

    /// <summary>Inflates a PNG and compares the stored sample words directly to the source.</summary>
    /// <param name="sample">The input raster and layout.</param>
    /// <param name="interlaced">Whether to write Adam7 passes.</param>
    /// <param name="cancellationToken">Cancels encoding and chunk reads.</param>
    /// <returns>Whether the header and every original sample match.</returns>
    private static bool Matches(WideSample sample, bool interlaced, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        PngEncoder.Encode16(sample.Words, sample.Size, sample.Stride, sample.Layout, interlaced, output, cancellationToken);
        var scanlines = PngWireSamples.Inflate(output.WrittenSpan, out var header, cancellationToken).AsSpan();
        if (header.Depth != PngHeader.WideDepth || header.Channels != sample.Channels || header.Size != sample.Size || header.Interlaced != interlaced)
        {
            return false;
        }

        foreach (var pass in PngPass.ForImage(interlaced))
        {
            var width = pass.Width(sample.Size.Width);
            if (width == 0 || pass.Height(sample.Size.Height) == 0)
            {
                continue;
            }

            if (!ComparePass(ref scanlines, sample, pass, width))
            {
                return false;
            }
        }

        return scanlines.IsEmpty;
    }

    /// <summary>Reverses filters on one pass and verifies big-endian sample ordering.</summary>
    /// <param name="scanlines">The remaining inflated raster bytes.</param>
    /// <param name="sample">Source sample storage.</param>
    /// <param name="pass">The pixel traversal for the pass.</param>
    /// <param name="width">The width of a reduced row.</param>
    /// <returns>Whether the stored pass matches the original samples.</returns>
    private static bool ComparePass(ref Span<byte> scanlines, WideSample sample, PngPass pass, int width)
    {
        var pixelBytes = sample.Channels * sizeof(ushort);
        var rowBytes = width * pixelBytes;
        ReadOnlySpan<byte> above = [];
        for (var y = pass.Y; y < sample.Size.Height; y += pass.StepY)
        {
            var row = scanlines.Slice(1, rowBytes);
            PngFilters.Undo(scanlines[0], row, above, pixelBytes);
            var offset = y * sample.Stride;
            for (var x = pass.X; x < sample.Size.Width; x += pass.StepX)
            {
                if (!ReadPixel(row, sample.Words.AsSpan(offset + (x * sample.Channels), sample.Channels)))
                {
                    return false;
                }

                row = row[pixelBytes..];
            }

            above = scanlines.Slice(1, rowBytes);
            scanlines = scanlines[(rowBytes + 1)..];
        }

        return true;
    }

    /// <summary>Checks each channel of one big-endian pixel.</summary>
    /// <param name="row">The wire bytes at the next pixel.</param>
    /// <param name="samples">The original native words.</param>
    /// <returns>Whether every sample matches.</returns>
    private static bool ReadPixel(ReadOnlySpan<byte> row, ReadOnlySpan<ushort> samples)
    {
        foreach (var sample in samples)
        {
            if (BinaryPrimitives.ReadUInt16BigEndian(row) != sample)
            {
                return false;
            }

            row = row[sizeof(ushort)..];
        }

        return true;
    }

    /// <summary>Strided 16-bit source samples for a wire-format check.</summary>
    /// <param name="Size">The dimensions.</param>
    /// <param name="Layout">The channel order.</param>
    /// <param name="Stride">The row distance in samples.</param>
    /// <param name="Channels">The number of channels per pixel.</param>
    /// <param name="Words">The input samples and padding.</param>
    private sealed record WideSample(ImageSize Size, Png16BitLayout Layout, int Stride, int Channels, ushort[] Words);
}
