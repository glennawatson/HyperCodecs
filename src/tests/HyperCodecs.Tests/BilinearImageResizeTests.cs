// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks exact-size, byte-oriented resampling in every supported layout.</summary>
public sealed class BilinearImageResizeTests
{
    /// <summary>Checks that fully transparent input does not contribute color.</summary>
    /// <param name="cancellationToken">Cancels the image edits.</param>
    /// <returns>A task that completes when the output colors are verified.</returns>
    [Test]
    public async Task Resize_StraightAlpha_DoesNotIntroduceTransparentColors(CancellationToken cancellationToken)
    {
        const int SourceWidth = 2;
        const int TargetWidth = 4;
        var source = RedGreenBlueAlphaImage.CopyFrom(new(SourceWidth, 1), Convert.FromHexString("FF0000FF0000FF00"), cancellationToken);
        var resized = ImageEdits.ResizeBilinear(source, new(TargetWidth, 1), cancellationToken);
        await Assert.That(Convert.ToHexString(resized.Pixels.Span)).IsEqualTo("FF0000FFFF0000BFFF00004000000000");
        await Assert.That(ReferenceEquals(ImageEdits.ResizeBilinear(source, source.Size, cancellationToken), source)).IsTrue();
    }

    /// <summary>Checks that one-pixel axes extend the edge and that row padding is not written.</summary>
    /// <param name="cancellationToken">Cancels resampling.</param>
    /// <returns>A task that completes when the destination bytes are verified.</returns>
    [Test]
    public async Task Resize_GrayPixelCentres_ExtendTheEdges(CancellationToken cancellationToken)
    {
        const int InputHeight = 2;
        const int OutputHeight = 3;
        const int OutputWidth = 5;
        var destination = new byte[(OutputHeight * OutputWidth) + 1];
        destination[^1] = byte.MaxValue;
        ImageEdits.ResizeBilinear([0, byte.MaxValue], new(1, InputHeight), new(OutputWidth, OutputHeight), ImageResampleLayout.Gray8, destination, cancellationToken);
        await Assert.That(Convert.ToHexString(destination)).IsEqualTo("00000000008080808080FFFFFFFFFFFF");
    }

    /// <summary>Checks that only a no-op resize can write overlapping buffers.</summary>
    /// <param name="cancellationToken">Cancels resampling.</param>
    /// <returns>A task that completes when the buffer and error are verified.</returns>
    [Test]
    public async Task Resize_OverlappingBuffers_AcceptsOnlyIdenticalDimensions(CancellationToken cancellationToken)
    {
        const int Width = 2;
        var data = Convert.FromHexString("010203");
        var size = new ImageSize(Width, 1);
        ImageEdits.ResizeBilinear(data.AsSpan(0, Width), size, size, ImageResampleLayout.Gray8, data.AsSpan(1), cancellationToken);
        await Assert.That(Convert.ToHexString(data)).IsEqualTo("010102");
        await Assert.That(() => ImageEdits.ResizeBilinear(data.AsSpan(0, Width), size, new(1, Width), ImageResampleLayout.Gray8, data.AsSpan(1), cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(Convert.ToHexString(data)).IsEqualTo("010102");
    }

    /// <summary>Checks argument bounds before an output write.</summary>
    /// <param name="cancellationToken">Cancels validation and resampling.</param>
    /// <returns>A task that completes when the argument checks are verified.</returns>
    [Test]
    public async Task Resize_InvalidLayoutOrSize_DoesNotWrite(CancellationToken cancellationToken)
    {
        const int InvalidLayout = 20;
        byte[] destination = [0x33];
        await Assert.That(() => ImageEdits.ResizeBilinear([], new(0, 1), new(1, 1), ImageResampleLayout.Gray8, destination, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => ImageEdits.ResizeBilinear([1], new(1, 1), new(1, 1), (ImageResampleLayout)InvalidLayout, destination, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => ImageEdits.ResizeBilinear([1], new(1, 1), new(int.MaxValue, int.MaxValue), ImageResampleLayout.Gray8, destination, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => ImageEdits.ResizeBilinear([], new(1, 1), new(1, 1), ImageResampleLayout.Gray8, destination, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => ImageEdits.ResizeBilinear([1], new(1, 1), new(1, 1), ImageResampleLayout.Gray8, [], cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(destination[0]).IsEqualTo((byte)0x33);
    }

    /// <summary>Checks cancellation before touching a caller-owned destination.</summary>
    /// <returns>A task that completes when cancellation is verified.</returns>
    [Test]
    public async Task Resize_Cancelled_DoesNotWrite()
    {
        const int TargetWidth = 2;
        var cancellationToken = new CancellationToken(canceled: true);
        byte[] output = [0x22, 0x33];
        await Assert.That(() => ImageEdits.ResizeBilinear([1], new(1, 1), new(TargetWidth, 1), ImageResampleLayout.Gray8, output, cancellationToken))
            .Throws<OperationCanceledException>();
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("2233");
    }

    /// <summary>Checks bounded column tiles and randomized input against a double-precision four-tap reference.</summary>
    /// <param name="layout">The sample layout under test.</param>
    /// <param name="cancellationToken">Cancels generation and resampling.</param>
    [Test]
    [Arguments(ImageResampleLayout.Gray8)]
    [Arguments(ImageResampleLayout.RedGreenBlueUnused8)]
    [Arguments(ImageResampleLayout.PremultipliedBlueGreenRedAlpha8)]
    [Arguments(ImageResampleLayout.RedGreenBlueAlpha8)]
    public void Resize_GeneratedRasters_MatchesReference(ImageResampleLayout layout, CancellationToken cancellationToken)
    {
        const int WidthLimit = 273;
        const int HeightLimit = 13;
        const int Cases = 120;
        var sizes = Gen.Select(Gen.Int[1, WidthLimit], Gen.Int[1, HeightLimit], static (width, height) => new ImageSize(width, height));
        var channels = layout == ImageResampleLayout.Gray8 ? 1 : ImageSize.PixelBytes;
        var samples = Gen.Select(sizes, sizes, Gen.Int, static (source, target, seed) => new ResizeCase(source, target, seed));
        samples.Sample(sample => CheckReference(sample, layout, channels, cancellationToken), seed: "0N0XIzNsQ0O2", iter: Cases, threads: 1);
    }

    /// <summary>Checks generated packed bytes against direct double-precision weighted sampling.</summary>
    /// <param name="sample">The dimensions and random seed.</param>
    /// <param name="layout">The sample layout.</param>
    /// <param name="channels">The number of bytes in a pixel.</param>
    /// <param name="cancellationToken">Cancels resampling.</param>
    /// <returns>Whether output samples agree within one byte step.</returns>
    private static bool CheckReference(ResizeCase sample, ImageResampleLayout layout, int channels, CancellationToken cancellationToken)
    {
        var input = new byte[sample.Source.Width * sample.Source.Height * channels];
        var output = new byte[sample.Target.Width * sample.Target.Height * channels];
        new SeededRandom(sample.Seed).NextBytes(input);
        ImageEdits.ResizeBilinear(input, sample.Source, sample.Target, layout, output, cancellationToken);
        if (sample.Source == sample.Target)
        {
            return input.AsSpan().SequenceEqual(output);
        }

        for (var y = 0; y < sample.Target.Height; y++)
        {
            var row = output.AsSpan(y * sample.Target.Width * channels, sample.Target.Width * channels);
            if (!CheckRow(input, row, y, sample, layout == ImageResampleLayout.RedGreenBlueAlpha8, channels))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks a row by summing contributions in source-pixel order.</summary>
    /// <param name="input">The source bytes.</param>
    /// <param name="row">The actual row.</param>
    /// <param name="y">The output row index.</param>
    /// <param name="sample">The source and target dimensions.</param>
    /// <param name="alphaWeighted">Whether the colors need alpha weighting.</param>
    /// <param name="channels">The number of bytes in a pixel.</param>
    /// <returns>Whether the output is within one sample of the mathematical reference.</returns>
    private static bool CheckRow(ReadOnlySpan<byte> input, ReadOnlySpan<byte> row, int y, ResizeCase sample, bool alphaWeighted, int channels)
    {
        Span<double> workspace = stackalloc double[ImageSize.PixelBytes];
        var expected = workspace[..channels];
        var vertical = Position(y, sample.Source.Height, sample.Target.Height);
        for (var x = 0; x < sample.Target.Width; x++)
        {
            var horizontal = Position(x, sample.Source.Width, sample.Target.Width);
            ReferencePixel(input, sample.Source, new(horizontal, vertical), expected, alphaWeighted);
            var actual = row.Slice(x * channels, channels);
            if (!Matches(expected, actual, alphaWeighted))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Compares a reference pixel with the quantized packed output.</summary>
    /// <param name="expected">The reference pixel channels.</param>
    /// <param name="actual">The output bytes.</param>
    /// <param name="alphaWeighted">Whether zero-opacity output must be transparent black.</param>
    /// <returns>Whether the visible channels agree within one byte step.</returns>
    private static bool Matches(ReadOnlySpan<double> expected, ReadOnlySpan<byte> actual, bool alphaWeighted)
    {
        if (alphaWeighted && actual[^1] == 0)
        {
            return expected[^1] <= 1 && actual[..^1].IndexOfAnyExcept((byte)0) < 0;
        }

        for (var channel = 0; channel < actual.Length; channel++)
        {
            if (Math.Abs(actual[channel] - Math.Round(expected[channel])) > 1)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Computes the mathematical sample position and extends the input edge.</summary>
    /// <param name="index">The output coordinate.</param>
    /// <param name="source">The input length.</param>
    /// <param name="target">The output length.</param>
    /// <returns>The clamped input coordinate.</returns>
    private static double Position(int index, int source, int target)
    {
        const double Half = 0.5;
        return Math.Clamp((((index + Half) * source) / target) - Half, 0, source - 1);
    }

    /// <summary>Calculates a reference pixel by applying each pixel's full bilinear weight.</summary>
    /// <param name="source">The source bytes.</param>
    /// <param name="size">The source dimensions.</param>
    /// <param name="point">The unsnapped source sample position.</param>
    /// <param name="expected">Receives the unrounded reference channels.</param>
    /// <param name="alphaWeighted">Whether to account for opacity.</param>
    private static void ReferencePixel(ReadOnlySpan<byte> source, ImageSize size, SamplePoint point, Span<double> expected, bool alphaWeighted)
    {
        expected.Clear();
        var channels = expected.Length;
        var left = (int)point.X;
        var top = (int)point.Y;
        for (var y = top; y <= Math.Min(top + 1, size.Height - 1); y++)
        {
            for (var x = left; x <= Math.Min(left + 1, size.Width - 1); x++)
            {
                var weight = (1 - Math.Abs(x - point.X)) * (1 - Math.Abs(y - point.Y));
                AddPixel(source.Slice(((y * size.Width) + x) * channels, channels), expected, weight, alphaWeighted);
            }
        }

        if (!alphaWeighted || expected[^1] <= 0)
        {
            return;
        }

        for (var channel = 0; channel < expected.Length - 1; channel++)
        {
            expected[channel] /= expected[^1];
        }
    }

    /// <summary>Accumulates one source pixel's weighted channels.</summary>
    /// <param name="pixel">The contributing source pixel.</param>
    /// <param name="expected">The running channel sums.</param>
    /// <param name="weight">The bilinear weight of the pixel.</param>
    /// <param name="alphaWeighted">Whether to weight color by alpha.</param>
    private static void AddPixel(ReadOnlySpan<byte> pixel, Span<double> expected, double weight, bool alphaWeighted)
    {
        var colorWeight = alphaWeighted ? weight * pixel[^1] : weight;
        var count = alphaWeighted ? pixel.Length - 1 : pixel.Length;
        for (var channel = 0; channel < count; channel++)
        {
            expected[channel] += pixel[channel] * colorWeight;
        }

        if (alphaWeighted)
        {
            expected[^1] += colorWeight;
        }
    }

    /// <summary>A generated pair of raster dimensions and its input seed.</summary>
    /// <param name="Source">The source dimensions.</param>
    /// <param name="Target">The target dimensions.</param>
    /// <param name="Seed">The seed for source bytes.</param>
    private readonly record struct ResizeCase(ImageSize Source, ImageSize Target, int Seed);

    /// <summary>The two coordinates within the source raster.</summary>
    /// <param name="X">The column position.</param>
    /// <param name="Y">The row position.</param>
    private readonly record struct SamplePoint(double X, double Y);
}
