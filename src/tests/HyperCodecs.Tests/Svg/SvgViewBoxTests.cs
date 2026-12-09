// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks view box parsing and aspect ratio mapping.</summary>
public sealed class SvgViewBoxTests
{
    /// <summary>The destination for the mapping tests.</summary>
    private static readonly SvgViewBox Viewport = new(0, 0, 200, 100);

    /// <summary>The view box for the mapping tests.</summary>
    private static readonly SvgViewBox Box = new(0, 0, 50, 50);

    /// <summary>Uses the viewport when no box is given and reads the four numbers otherwise.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_NullAndNumbers_ReturnsTheBox()
    {
        await Assert.That(SvgViewBox.Read(null, Viewport)).IsEqualTo(Viewport);
        await Assert.That(SvgViewBox.Read("1 2 3 4", Viewport)).IsEqualTo(new(1, 0x02, 0x03, 0x04));
    }

    /// <summary>Refuses boxes that are short, long or have negative sizes.</summary>
    /// <param name="text">The view box text.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("1 2 3")]
    [Arguments("1 2 3 4 5")]
    [Arguments("0 0 -1 4")]
    [Arguments("0 0 4 -1")]
    [Arguments("a b c d")]
    public async Task Read_BadBox_ThrowsInvalidData(string text) =>
        await Assert.That(() => SvgViewBox.Read(text, Viewport)).Throws<InvalidDataException>();

    /// <summary>Maps with each alignment and scaling rule.</summary>
    /// <param name="aspect">The preserveAspectRatio value.</param>
    /// <param name="scale">The expected horizontal scale.</param>
    /// <param name="shift">The expected horizontal translation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(null, 2F, 50F)]
    [Arguments("xMidYMid meet", 2F, 50F)]
    [Arguments("xMinYMin meet", 2F, 0F)]
    [Arguments("xMaxYMax meet", 2F, 100F)]
    [Arguments("defer xMinYMin", 2F, 0F)]
    [Arguments("xMidYMid slice", 4F, 0F)]
    [Arguments("none", 4F, 0F)]
    [Arguments("defer none", 4F, 0F)]
    [Arguments("  xMaxYMid  ", 2F, 100F)]
    [Arguments("", 2F, 50F)]
    public async Task Map_Aspect_AlignsAndScales(string? aspect, float scale, float shift)
    {
        var matrix = Box.Map(Viewport, aspect);

        await Assert.That(matrix.M11).IsEqualTo(scale);
        await Assert.That(matrix.M31).IsEqualTo(shift);
    }

    /// <summary>Aligns vertically with each keyword.</summary>
    /// <param name="aspect">The preserveAspectRatio value.</param>
    /// <param name="shift">The expected vertical translation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("xMidYMin slice", 0F)]
    [Arguments("xMidYMax slice", -100F)]
    [Arguments("xMidYMid slice", -50F)]
    public async Task Map_Slice_AlignsVertically(string aspect, float shift) =>
        await Assert.That(Box.Map(Viewport, aspect).M32).IsEqualTo(shift);
}
