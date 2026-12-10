// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks a resample through a plan worked out beforehand against a one-off resample, for generated sizes and curves.</summary>
public sealed class ImageResamplePlanFuzzTests
{
    /// <summary>The generated cases.</summary>
    private const int Cases = 150;

    /// <summary>The largest generated edge, enough for shrinking and enlarging by several times in either direction.</summary>
    private const int MostEdge = 48;

    /// <summary>The number of resample curves.</summary>
    private const int Kernels = 5;

    /// <summary>Checks a plan gives exactly the bytes of a one-off resample.</summary>
    [Test]
    public void Copy_GeneratedSizes_MatchTheOneOffResample() =>
        Gen.Select(Size(), Size(), Gen.Int[0, Kernels - 1], Gen.Int, static (from, to, kernel, seed) => new PlanCase(from, to, (ImageResampleKernel)kernel, seed))
            .Sample(Matches, seed: "3cIy0Zf7nA5o", iter: Cases, threads: 1);

    /// <summary>Generates a size.</summary>
    /// <returns>The generator.</returns>
    private static Gen<ImageSize> Size() => Gen.Select(Gen.Int[1, MostEdge], Gen.Int[1, MostEdge], static (width, height) => new ImageSize(width, height));

    /// <summary>Resamples both ways and compares.</summary>
    /// <param name="test">The case.</param>
    /// <returns>Whether the bytes are the same.</returns>
    private static bool Matches(PlanCase test)
    {
        using var plan = ImageResamplePlan.Create(test.From, test.To, test.Kernel);
        using var source = ImageFrame.Create(test.From);
        new SeededRandom(test.Seed).NextBytes(source.Pixels);
        ImageAlpha.Premultiply(source.Pixels, source.Pixels);
        using var planned = ImageFrame.Create(test.To);
        ImageResample.Copy(source, planned, plan, CancellationToken.None);
        using var expected = ImageResample.ToFrame(source, test.To, test.Kernel, CancellationToken.None);
        return planned.Pixels.SequenceEqual(expected.Pixels);
    }

    /// <summary>A plan case.</summary>
    /// <param name="From">The source size.</param>
    /// <param name="To">The result size.</param>
    /// <param name="Kernel">The resample curve.</param>
    /// <param name="Seed">The source pixel seed.</param>
    private sealed record PlanCase(ImageSize From, ImageSize To, ImageResampleKernel Kernel, int Seed);
}
