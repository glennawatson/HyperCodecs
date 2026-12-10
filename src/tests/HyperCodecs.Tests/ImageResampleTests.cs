// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks resampling premultiplied images with each curve.</summary>
public sealed class ImageResampleTests
{
    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>A two-pixel result.</summary>
    private const int TwoPixels = 2;

    /// <summary>A four-pixel result.</summary>
    private const int FourPixels = 4;

    /// <summary>A nine-pixel result.</summary>
    private const int NinePixels = 9;

    /// <summary>The largest error a curve value may have.</summary>
    private const double CurveTolerance = 1e-12;

    /// <summary>Checks each curve's value at points its published formula fixes.</summary>
    /// <param name="kernel">The curve.</param>
    /// <param name="distance">The distance from the centre.</param>
    /// <param name="expected">The value the formula gives.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ImageResampleKernel.Box, 0.25, 1.0)]
    [Arguments(ImageResampleKernel.Box, 0.75, 0.0)]
    [Arguments(ImageResampleKernel.Triangle, 0.5, 0.5)]
    [Arguments(ImageResampleKernel.CatmullRom, 0.0, 1.0)]
    [Arguments(ImageResampleKernel.CatmullRom, 0.5, 0.5625)]
    [Arguments(ImageResampleKernel.CatmullRom, 1.0, 0.0)]
    [Arguments(ImageResampleKernel.CatmullRom, 1.5, -0.0625)]
    [Arguments(ImageResampleKernel.Mitchell, 0.0, 8.0 / 9.0)]
    [Arguments(ImageResampleKernel.Mitchell, 1.0, 1.0 / 18.0)]
    [Arguments(ImageResampleKernel.Mitchell, 2.0, 0.0)]
    [Arguments(ImageResampleKernel.Lanczos3, 0.0, 1.0)]
    [Arguments(ImageResampleKernel.Lanczos3, 1.0, 0.0)]
    [Arguments(ImageResampleKernel.Lanczos3, 3.0, 0.0)]
    public async Task Weight_KnownPoints_MatchTheFormula(ImageResampleKernel kernel, double distance, double expected) =>
        await Assert.That(ResampleKernels.Weight(kernel, distance)).IsEqualTo(expected).Within(CurveTolerance);

    /// <summary>Checks doubling a black-to-white pair with straight-line weights gives the bilinear quarter points.</summary>
    /// <param name="cancellationToken">Cancels the resample.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Copy_TriangleDoubling_GivesQuarterPoints(CancellationToken cancellationToken) =>
        await Assert.That(ResampleRow("000000FFFFFFFFFF", FourPixels, ImageResampleKernel.Triangle, cancellationToken)).IsEqualTo("000000FF404040FFBFBFBFFFFFFFFFFF");

    /// <summary>Checks halving with the box curve averages each pair.</summary>
    /// <param name="cancellationToken">Cancels the resample.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Copy_BoxHalving_AveragesPairs(CancellationToken cancellationToken) =>
        await Assert.That(ResampleRow("0A0A0AFF1E1E1EFF404040FF606060FF", TwoPixels, ImageResampleKernel.Box, cancellationToken)).IsEqualTo("141414FF505050FF");

    /// <summary>Checks Catmull-Rom ringing past a hard edge is clamped so colours never exceed alpha.</summary>
    /// <param name="cancellationToken">Cancels the resample.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Copy_RingingAtAnEdge_StaysPremultiplied(CancellationToken cancellationToken)
    {
        var pixels = Convert.FromHexString(ResampleRow("00000000000000008080808080808080", NinePixels, ImageResampleKernel.CatmullRom, cancellationToken));
        using (Assert.Multiple())
        {
            for (var pixel = 0; pixel < pixels.Length; pixel += PixelBytes)
            {
                await Assert.That(pixels[pixel]).IsLessThanOrEqualTo(pixels[pixel + PixelBytes - 1]);
            }
        }
    }

    /// <summary>Checks a frame resampled to its own size is copied unchanged.</summary>
    /// <param name="cancellationToken">Cancels the resample.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ToFrame_SameSize_CopiesUnchanged(CancellationToken cancellationToken)
    {
        const int Side = 5;
        using var frame = ImageFrame.Create(new(Side, Side));
        new SeededRandom(Side).NextBytes(frame.Pixels);
        using var result = ImageResample.ToFrame(frame, frame.Size, ImageResampleKernel.Mitchell, cancellationToken);
        await Assert.That(result.Pixels.SequenceEqual(frame.Pixels)).IsTrue();
    }

    /// <summary>Checks a plan to the same size copies unchanged too, rather than softening the frame with a smoothing curve.</summary>
    /// <param name="cancellationToken">Cancels the resample.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Copy_SameSizePlan_CopiesUnchanged(CancellationToken cancellationToken)
    {
        const int Width = 25;
        const int Height = 3;
        using var frame = ImageFrame.Create(new(Width, Height));
        new SeededRandom(Width).NextBytes(frame.Pixels);
        ImageAlpha.Premultiply(frame.Pixels, frame.Pixels);
        using var plan = ImageResamplePlan.Create(frame.Size, frame.Size, ImageResampleKernel.Mitchell);
        using var result = ImageFrame.Create(frame.Size);

        ImageResample.Copy(frame, result, plan, cancellationToken);

        await Assert.That(result.Pixels.SequenceEqual(frame.Pixels)).IsTrue();
    }

    /// <summary>Checks unknown curves, overlapping buffers and cancelled calls are refused.</summary>
    /// <param name="cancellationToken">Cancels the resample.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Copy_BadArguments_Throw(CancellationToken cancellationToken)
    {
        using var frame = ImageFrame.Create(new(PixelBytes, PixelBytes));
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        using (Assert.Multiple())
        {
            await Assert.That(() => ImageResample.ToFrame(frame, new(1, 1), (ImageResampleKernel)byte.MaxValue, cancellationToken)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => ResampleOntoItself(cancellationToken)).Throws<ArgumentException>();
            await Assert.That(() => ImageResample.ToFrame(frame, new(1, 1), ImageResampleKernel.Box, cancelled.Token)).Throws<OperationCanceledException>();
        }
    }

    /// <summary>Resamples one row of pixels written in hex.</summary>
    /// <param name="hex">The premultiplied pixels.</param>
    /// <param name="result">The result width.</param>
    /// <param name="kernel">The curve.</param>
    /// <param name="cancellationToken">Cancels the resample.</param>
    /// <returns>The result pixels in hex.</returns>
    private static string ResampleRow(string hex, int result, ImageResampleKernel kernel, CancellationToken cancellationToken)
    {
        var source = Convert.FromHexString(hex);
        var pixels = new byte[result * PixelBytes];
        ImageResample.Copy(source, ImageBufferLayout.Packed(new(source.Length / PixelBytes, 1)), pixels, ImageBufferLayout.Packed(new(result, 1)), kernel, cancellationToken);
        return Convert.ToHexString(pixels);
    }

    /// <summary>Resamples a buffer into itself.</summary>
    /// <param name="cancellationToken">Cancels the resample.</param>
    private static void ResampleOntoItself(CancellationToken cancellationToken)
    {
        var pixels = new byte[PixelBytes * PixelBytes * PixelBytes];
        ImageResample.Copy(pixels, ImageBufferLayout.Packed(new(PixelBytes, PixelBytes)), pixels, ImageBufferLayout.Packed(new(1, 1)), ImageResampleKernel.Box, cancellationToken);
    }
}
