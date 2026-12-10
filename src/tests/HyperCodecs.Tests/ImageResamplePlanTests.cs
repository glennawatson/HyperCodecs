// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks resampling with weights worked out beforehand.</summary>
public sealed class ImageResamplePlanTests
{
    /// <summary>The source size.</summary>
    private static readonly ImageSize Source = new(37, 23);

    /// <summary>The result size.</summary>
    private static readonly ImageSize Result = new(19, 41);

    /// <summary>Checks every curve gives the same bytes through a plan as through a one-off resample, for repeated frames.</summary>
    /// <param name="kernel">The curve.</param>
    /// <param name="cancellationToken">Cancels the resamples.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ImageResampleKernel.Box)]
    [Arguments(ImageResampleKernel.Triangle)]
    [Arguments(ImageResampleKernel.CatmullRom)]
    [Arguments(ImageResampleKernel.Mitchell)]
    [Arguments(ImageResampleKernel.Lanczos3)]
    public async Task Copy_WithPlan_MatchesTheOneOffResample(ImageResampleKernel kernel, CancellationToken cancellationToken)
    {
        const int Seed = 61;
        const int Frames = 2;
        using var plan = ImageResamplePlan.Create(Source, Result, kernel);
        using var source = ImageFrame.Create(Source);
        using var planned = ImageFrame.Create(Result);
        var random = new SeededRandom(Seed);
        var same = true;
        for (var frame = 0; frame < Frames; frame++)
        {
            random.NextBytes(source.Pixels);
            ImageAlpha.Premultiply(source.Pixels, source.Pixels);
            ImageResample.Copy(source, planned, plan, cancellationToken);
            using var expected = ImageResample.ToFrame(source, Result, kernel, cancellationToken);
            same &= planned.Pixels.SequenceEqual(expected.Pixels);
        }

        await Assert.That(same).IsTrue();
    }

    /// <summary>Checks a plan refuses frames of other sizes.</summary>
    /// <param name="cancellationToken">Cancels the resample.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Copy_OtherSizes_Throws(CancellationToken cancellationToken)
    {
        using var plan = ImageResamplePlan.Create(Source, Result, ImageResampleKernel.Triangle);
        using var source = ImageFrame.Create(Result);
        using var destination = ImageFrame.Create(Result);
        await Assert.That(() => ImageResample.Copy(source, destination, plan, cancellationToken)).Throws<ArgumentException>();
    }

    /// <summary>Checks a disposed plan throws.</summary>
    /// <param name="cancellationToken">Cancels the resample.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Copy_DisposedPlan_Throws(CancellationToken cancellationToken)
    {
        var plan = ImageResamplePlan.Create(Source, Result, ImageResampleKernel.Triangle);
        plan.Dispose();
        plan.Dispose();
        using var source = ImageFrame.Create(Source);
        using var destination = ImageFrame.Create(Result);
        await Assert.That(() => ImageResample.Copy(source, destination, plan, cancellationToken)).Throws<ObjectDisposedException>();
    }

    /// <summary>Checks a plan refuses an empty size.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_EmptySize_Throws() =>
        await Assert.That(static () => ImageResamplePlan.Create(Source, new(0, 1), ImageResampleKernel.Box)).Throws<ArgumentOutOfRangeException>();
}
