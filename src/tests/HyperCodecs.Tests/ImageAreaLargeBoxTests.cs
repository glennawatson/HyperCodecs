// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks gray reductions whose box is larger than one accumulation batch.</summary>
public sealed class ImageAreaLargeBoxTests
{
    /// <summary>The side of the source image.</summary>
    private const int Side = 256;

    /// <summary>The level that reduces the whole image to one pixel.</summary>
    private const int Level = 8;

    /// <summary>Averages a uniform gray image into one pixel for both gray filters.</summary>
    /// <param name="layout">The gray layout.</param>
    /// <param name="token">Cancels the reduction.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(ImageAreaLayout.Gray8)]
    [Arguments(ImageAreaLayout.Coverage8)]
    public async Task ReduceArea_UniformLargeBox_KeepsTheValue(ImageAreaLayout layout, CancellationToken token)
    {
        const byte Value = 0x80;
        var source = new byte[Side * Side];
        source.AsSpan().Fill(Value);
        var result = new byte[1];
        ImageEdits.ReduceArea(source, new(Side, Side), Level, layout, result, token);
        await Assert.That(result[0]).IsEqualTo(Value);
    }
}
