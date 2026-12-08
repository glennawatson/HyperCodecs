// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the level-shift fill of empty reconstructed components.</summary>
public sealed class Jpeg2000ComponentPixelsTests
{
    /// <summary>The width of the filled area.</summary>
    private const int Width = 2;

    /// <summary>The height of the filled area.</summary>
    private const int Height = 2;

    /// <summary>The level shift of an unsigned eight-bit component.</summary>
    private const int Bias = 0x80;

    /// <summary>Fills only the visible columns of each row when the output stride is wider than the area.</summary>
    /// <param name="token">Cancels filling.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FillPlane_WiderStride_LeavesTheGapUntouched(CancellationToken token)
    {
        const int Stride = Width + 1;
        var plane = new int[Stride * Height];

        Jpeg2000ComponentPixels.FillPlane(new(Width, Height), new(Jpeg2000SamplePrecision.ByteBits, false), plane, Stride, token);

        await Assert.That(plane.AsSpan().SequenceEqual([Bias, Bias, 0, Bias, Bias, 0])).IsTrue();
    }

    /// <summary>Fills a contiguous area in one pass when the stride equals the width.</summary>
    /// <param name="token">Cancels filling.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FillPlane_ExactStride_FillsEverySample(CancellationToken token)
    {
        var plane = new int[Width * Height];

        Jpeg2000ComponentPixels.FillPlane(new(Width, Height), new(Jpeg2000SamplePrecision.ByteBits, false), plane, Width, token);

        await Assert.That(Array.TrueForAll(plane, static value => value == Bias)).IsTrue();
    }
}
