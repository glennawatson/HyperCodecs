// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Verifies clipped box reduction and exact-size downsampling of packed samples.</summary>
public sealed class ImageBoxReductionTests
{
    /// <summary>Checks a non-power-of-two reduction with a tie and clipped edges.</summary>
    /// <param name="cancellationToken">Cancels reduction.</param>
    /// <returns>A task that completes after validating the buffer.</returns>
    [Test]
    public async Task ReduceBox_Gray_ClipsBothEdgesAndRoundsHalfUp(CancellationToken cancellationToken)
    {
        const int Width = 5;
        const int Height = 4;
        const int Factor = 3;
        const int ReducedSide = 2;
        var size = new ImageSize(Width, Height);
        var samples = Convert.FromHexString("000102030405060708090A0B0C0D0E0F10111213");
        var output = Convert.FromHexString("FFFFFFFF7E");

        ImageEdits.ReduceBox(samples, size, Factor, ImageResampleLayout.Gray8, output, cancellationToken);

        await Assert.That(ImageEdits.GetBoxReducedSize(size, Factor, ImageResampleLayout.Gray8)).IsEqualTo(new(ReducedSide, ReducedSide));
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("060910137E");
    }

    /// <summary>Checks that hidden RGB does not contribute, including when the whole box is transparent.</summary>
    /// <param name="cancellationToken">Cancels reduction.</param>
    /// <returns>A task that completes after verifying the alpha-weighted bytes.</returns>
    [Test]
    public async Task ReduceBox_RedGreenBlueAlpha_WeightsColorsAndClearsInvisibleOutput(CancellationToken cancellationToken)
    {
        const int Width = 4;
        const int Factor = 2;
        var samples = Convert.FromHexString("FF0000FF0000FF0000FFFF00FFFF0000");
        var output = new byte[samples.Length / Factor];
        ImageEdits.ReduceBox(samples, new(Width, 1), Factor, ImageResampleLayout.RedGreenBlueAlpha8, output, cancellationToken);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("FF00008000000000");
    }

    /// <summary>Checks that a wide box can cross both the row batch and 32-bit weighted-sum limits.</summary>
    /// <param name="cancellationToken">Cancels reduction.</param>
    /// <returns>A task that completes after checking the output color.</returns>
    [Test]
    public async Task ReduceBox_WideWeightedBox_DoesNotOverflow(CancellationToken cancellationToken)
    {
        const int Width = 17_111;
        const int Height = 5;
        var size = new ImageSize(Width, Height);
        var pixel = Convert.FromHexString("FF13D7FF");
        var samples = new byte[size.RedGreenBlueAlphaByteCount];
        for (var index = 0; index < samples.Length; index += pixel.Length)
        {
            pixel.CopyTo(samples.AsSpan(index, pixel.Length));
        }

        var output = new byte[pixel.Length];
        ImageEdits.ReduceBox(samples, size, int.MaxValue, ImageResampleLayout.RedGreenBlueAlpha8, output, cancellationToken);
        await Assert.That(output.AsSpan().SequenceEqual(pixel)).IsTrue();
    }

    /// <summary>Checks complete vectors, a scalar tail and both clipped edges in the factor-two kernels.</summary>
    /// <param name="layout">The four-byte sample layout.</param>
    /// <param name="cancellationToken">Cancels reduction.</param>
    /// <returns>A task that completes after checking every output byte.</returns>
    [Test]
    [Arguments(ImageResampleLayout.RedGreenBlueUnused8)]
    [Arguments(ImageResampleLayout.PremultipliedBlueGreenRedAlpha8)]
    [Arguments(ImageResampleLayout.RedGreenBlueAlpha8)]
    public async Task ReduceBox_FactorTwo_MatchesReferenceForPairsAndTail(ImageResampleLayout layout, CancellationToken cancellationToken)
    {
        const int Width = 21;
        const int Height = 5;
        const int Factor = 2;
        const int Seed = 8_463;
        var size = new ImageSize(Width, Height);
        var sample = new BoxCase(size, Factor, Seed);
        await Assert.That(CheckLayout(sample, layout, cancellationToken)).IsTrue();
    }

    /// <summary>Checks both sides of the exact single-precision normalization limit.</summary>
    /// <param name="width">The source width.</param>
    /// <param name="height">The source height.</param>
    /// <param name="cancellationToken">Cancels box reduction.</param>
    /// <returns>A task that completes after the weighted box agrees with integer arithmetic.</returns>
    [Test]
    [Arguments(17, 15)]
    [Arguments(16, 16)]
    public async Task ReduceBox_AtNormalizationLimit_MatchesIntegerReference(int width, int height, CancellationToken cancellationToken)
    {
        const int Seed = 823;
        var size = new ImageSize(width, height);
        var sample = new BoxCase(size, Math.Max(width, height), Seed);
        await Assert.That(CheckLayout(sample, ImageResampleLayout.RedGreenBlueAlpha8, cancellationToken)).IsTrue();
    }

    /// <summary>Checks bilinear-only, box-only, small intermediate and large intermediate paths.</summary>
    /// <param name="side">The source width and height.</param>
    /// <param name="target">The output width and height.</param>
    /// <param name="factor">The expected box side length.</param>
    /// <param name="cancellationToken">Cancels resampling.</param>
    /// <returns>A task that completes after both passes agree with explicit composition.</returns>
    [Test]
    [Arguments(7, 4, 1)]
    [Arguments(8, 4, 2)]
    [Arguments(8, 3, 2)]
    [Arguments(137, 44, 3)]
    public async Task Downsample_ComposesExplicitBoxAndBilinearPasses(int side, int target, int factor, CancellationToken cancellationToken)
    {
        const int Seed = 59;
        var source = new ImageSize(side, side);
        var size = new ImageSize(target, target);
        var samples = new byte[source.RedGreenBlueAlphaByteCount];
        new SeededRandom(Seed).NextBytes(samples);
        var expected = new byte[size.RedGreenBlueAlphaByteCount];
        var actual = new byte[size.RedGreenBlueAlphaByteCount];
        var box = new ImageSize(((side - 1) / factor) + 1, ((side - 1) / factor) + 1);
        var reduced = Reference(samples, source, factor, ImageSize.PixelBytes, alphaWeighted: false);
        ImageEdits.ResizeBilinear(reduced, box, size, ImageResampleLayout.RedGreenBlueUnused8, expected, cancellationToken);

        ImageEdits.Downsample(samples, source, size, ImageResampleLayout.RedGreenBlueUnused8, actual, cancellationToken);

        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks that in-place identity copying is valid and a resized image cannot overlap the source.</summary>
    /// <param name="cancellationToken">Cancels resampling.</param>
    /// <returns>A task that completes after checking overlap and bounds.</returns>
    [Test]
    public async Task Downsample_ValidatesOverlapAndRejectsEnlargement(CancellationToken cancellationToken)
    {
        const int Side = 3;
        const int LargeSide = 8;
        const int InvalidLayout = 99;
        var size = new ImageSize(Side, Side);
        var samples = Convert.FromHexString("010203040506070809");
        ImageEdits.Downsample(samples, size, size, ImageResampleLayout.Gray8, samples, cancellationToken);
        await Assert.That(Convert.ToHexString(samples)).IsEqualTo("010203040506070809");
        await Assert.That(() => ImageEdits.Downsample(samples, size, new(Side + 1, 1), ImageResampleLayout.Gray8, samples, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        var large = new byte[LargeSide * LargeSide];
        await Assert.That(() => ImageEdits.Downsample(large, new(LargeSide, LargeSide), size, ImageResampleLayout.Gray8, large, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => ImageEdits.ReduceBox(samples, size, 0, ImageResampleLayout.Gray8, samples, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => ImageEdits.GetBoxReducedSize(size, 1, (ImageResampleLayout)InvalidLayout)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks that cancellation leaves the output unchanged before any reduction starts.</summary>
    /// <returns>A task that completes after checking the cancellation response.</returns>
    [Test]
    public async Task Downsample_Cancelled_DoesNotWrite()
    {
        const int Side = 3;
        byte[] output = [0x48];
        var cancelled = new CancellationToken(canceled: true);
        await Assert.That(() => ImageEdits.Downsample(new byte[Side * Side], new(Side, Side), new(1, 1), ImageResampleLayout.Gray8, output, cancelled))
            .Throws<OperationCanceledException>();
        await Assert.That(output[0]).IsEqualTo((byte)0x48);
    }

    /// <summary>Checks generated byte values and box shapes against independent integer arithmetic.</summary>
    /// <param name="layout">The sample layout under test.</param>
    /// <param name="cancellationToken">Cancels the generated cases.</param>
    [Test]
    [Arguments(ImageResampleLayout.Gray8)]
    [Arguments(ImageResampleLayout.RedGreenBlueAlpha8)]
    [Arguments(ImageResampleLayout.RedGreenBlueUnused8)]
    [Arguments(ImageResampleLayout.PremultipliedBlueGreenRedAlpha8)]
    public void ReduceBox_GeneratedRasters_MatchClippedReference(ImageResampleLayout layout, CancellationToken cancellationToken)
    {
        const int MaximumWidth = 75;
        const int MaximumHeight = 31;
        const int MaximumFactor = 29;
        const int Cases = 150;
        var sizes = Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new ImageSize(width, height));
        Gen.Select(sizes, Gen.Int[1, MaximumFactor], Gen.Int, static (size, factor, seed) => new BoxCase(size, factor, seed))
            .Sample(sample => CheckLayout(sample, layout, cancellationToken), seed: "0N0XIzNsQ0O2", iter: Cases, threads: 1);
    }

    /// <summary>Compares a packed output and its dimensions against the reference calculation.</summary>
    /// <param name="sample">The generated dimensions, factor and random seed.</param>
    /// <param name="layout">The sample layout.</param>
    /// <param name="cancellationToken">Cancels reduction.</param>
    /// <returns>Whether each output sample agrees.</returns>
    private static bool CheckLayout(BoxCase sample, ImageResampleLayout layout, CancellationToken cancellationToken)
    {
        var channels = layout == ImageResampleLayout.Gray8 ? 1 : ImageSize.PixelBytes;
        var pixels = new byte[sample.Size.Width * sample.Size.Height * channels];
        new SeededRandom(sample.Seed).NextBytes(pixels);
        var expected = Reference(pixels, sample.Size, sample.Factor, channels, layout == ImageResampleLayout.RedGreenBlueAlpha8);
        var size = ImageEdits.GetBoxReducedSize(sample.Size, sample.Factor, layout);
        var output = new byte[size.Width * size.Height * channels];
        ImageEdits.ReduceBox(pixels, sample.Size, sample.Factor, layout, output, cancellationToken);
        return output.AsSpan().SequenceEqual(expected);
    }

    /// <summary>Averages each clipped box independently of the production traversal and SIMD kernels.</summary>
    /// <param name="source">The input bytes.</param>
    /// <param name="size">The input dimensions.</param>
    /// <param name="factor">The whole box side length.</param>
    /// <param name="channels">The bytes in each packed pixel.</param>
    /// <param name="alphaWeighted">Whether to weight colors by the final sample.</param>
    /// <returns>The reduced bytes.</returns>
    private static byte[] Reference(ReadOnlySpan<byte> source, ImageSize size, int factor, int channels, bool alphaWeighted)
    {
        if (factor == 1 || size == new ImageSize(1, 1))
        {
            return source.ToArray();
        }

        var width = (int)Math.Ceiling((double)size.Width / factor);
        var height = (int)Math.Ceiling((double)size.Height / factor);
        var output = new byte[width * height * channels];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var block = new BoxBounds(x * factor, y * factor, Math.Min((x + 1) * factor, size.Width), Math.Min((y + 1) * factor, size.Height));
                ReferenceBlock(source, size.Width, block, output.AsSpan(((y * width) + x) * channels, channels), alphaWeighted);
            }
        }

        return output;
    }

    /// <summary>Computes each output channel by traversing the box pixels in order.</summary>
    /// <param name="source">The input bytes.</param>
    /// <param name="stride">The number of pixels in each source row.</param>
    /// <param name="block">The clipped source coordinates.</param>
    /// <param name="output">The packed target pixel.</param>
    /// <param name="alphaWeighted">Whether to use alpha weights.</param>
    private static void ReferenceBlock(ReadOnlySpan<byte> source, int stride, BoxBounds block, Span<byte> output, bool alphaWeighted)
    {
        const int Halve = 2;
        var count = (block.Bottom - block.Top) * (block.Right - block.Left);
        var last = output.Length - 1;
        var opacity = Sum(source, stride, block, output.Length, last, weighted: false);
        output[last] = (byte)((opacity + (count / Halve)) / count);
        if (alphaWeighted && output[last] == 0)
        {
            output.Clear();
            return;
        }

        var divisor = alphaWeighted ? opacity : count;
        for (var channel = 0; channel < last; channel++)
        {
            var sum = Sum(source, stride, block, output.Length, channel, alphaWeighted);
            output[channel] = (byte)((sum + (divisor / Halve)) / divisor);
        }
    }

    /// <summary>Adds one channel over the clipped box.</summary>
    /// <param name="source">The input bytes.</param>
    /// <param name="stride">The number of source columns.</param>
    /// <param name="block">The clipped box bounds.</param>
    /// <param name="channels">The packed bytes per pixel.</param>
    /// <param name="channel">The channel to sum.</param>
    /// <param name="weighted">Whether to weight by alpha.</param>
    /// <returns>The sum of contributing samples.</returns>
    private static long Sum(ReadOnlySpan<byte> source, int stride, BoxBounds block, int channels, int channel, bool weighted)
    {
        long value = 0;
        for (var y = block.Top; y < block.Bottom; y++)
        {
            for (var x = block.Left; x < block.Right; x++)
            {
                var offset = ((y * stride) + x) * channels;
                var weight = weighted ? source[offset + channels - 1] : 1;
                value += source[offset + channel] * weight;
            }
        }

        return value;
    }

    /// <summary>A generated reduction case.</summary>
    /// <param name="Size">The source dimensions.</param>
    /// <param name="Factor">The box side length.</param>
    /// <param name="Seed">The seed for the input samples.</param>
    private readonly record struct BoxCase(ImageSize Size, int Factor, int Seed);

    /// <summary>The inclusive and exclusive limits of a reference box.</summary>
    /// <param name="Left">The first column.</param>
    /// <param name="Top">The first row.</param>
    /// <param name="Right">The exclusive column limit.</param>
    /// <param name="Bottom">The exclusive row limit.</param>
    private readonly record struct BoxBounds(int Left, int Top, int Right, int Bottom);
}
