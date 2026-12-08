// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks the path data reader.</summary>
public sealed class SvgPathTests
{
    /// <summary>Reads every command in both cases and with implicit repeats.</summary>
    /// <param name="data">The path data.</param>
    /// <param name="contours">The expected contour count.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("M1 1L5 1V5H1Z", 1)]
    [Arguments("m1 1l4 0v4h-4z", 1)]
    [Arguments("M1 1 5 1 5 5", 1)]
    [Arguments("m1 1 4 0 0 4", 1)]
    [Arguments("M1 1C2 2 3 2 4 1S6 0 7 1s2 2 3 1", 1)]
    [Arguments("M1 1Q2 3 4 1T7 1t2 0", 1)]
    [Arguments("M1 1A2 2 0 0 1 5 1a2 2 30 1 0 4 0", 1)]
    [Arguments("M1 1L2 2ZM5 5L6 6Z", 2)]
    [Arguments("M1 1L2 2Z L5 5", 2)]
    [Arguments("M1 1S4 4 5 5", 1)]
    [Arguments("M1 1T4 4", 1)]
    [Arguments("M1 1 M2 2", 2)]
    [Arguments("M1 1 L 2 2 Q 3 3 4 4 T 5 5 C 1 1 2 2 3 3 S 4 4 5 5", 1)]
    [Arguments("", 0)]
    public async Task Read_Data_BuildsContours(string data, int contours, CancellationToken cancellationToken) =>
        await Assert.That(SvgPath.Read(data, cancellationToken).Count).IsEqualTo(contours);

    /// <summary>Refuses path data that is malformed.</summary>
    /// <param name="data">The path data.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("L1 1")]
    [Arguments("1 1")]
    [Arguments("M1")]
    [Arguments("M1 1 X")]
    [Arguments("M1 1 L2")]
    [Arguments("M1 1 H")]
    [Arguments("M1 1 V")]
    [Arguments("M1 1 C1 1 2 2")]
    [Arguments("M1 1 Q1 1")]
    [Arguments("M1 1 A1 1 0 2 0 3 3")]
    [Arguments("M1 1 A1 1 0 0 3 3 3")]
    [Arguments("M1 1 L2 2,")]
    [Arguments("M1 1Z 5 5")]
    public async Task Read_BadData_ThrowsInvalidData(string data, CancellationToken cancellationToken) =>
        await Assert.That(() => SvgPath.Read(data, cancellationToken)).Throws<InvalidDataException>();

    /// <summary>Strokes lines that join collinearly, double back, or are a single point.</summary>
    /// <param name="path">The path data.</param>
    /// <param name="join">The join type.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MatrixDataSource]
    public async Task Stroke_AwkwardJoins_DoNotThrow(
        [Matrix("M2 8H8H14", "M2 8H12H2", "M5 5", "M5 5Z", "M2 2L14 8L2 14Z", "M2 8L8 8L8 8L14 8")] string path,
        [Matrix("miter", "bevel", "round")] string join,
        CancellationToken cancellationToken)
    {
        var body = $"<path d=\"{path}\" fill=\"none\" stroke=\"red\" stroke-width=\"3\" stroke-linejoin=\"{join}\" stroke-linecap=\"square\"/>";

        await Assert.That(SvgTestFile.Render(body, cancellationToken).Length).IsEqualTo(SvgTestFile.Side * SvgTestFile.Side * 0x04);
    }

    /// <summary>Stops reading when the token is cancelled.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_Cancelled_ThrowsOperationCanceled()
    {
        var token = new CancellationToken(canceled: true);

        await Assert.That(() => SvgPath.Read("M1 1L2 2", token)).Throws<OperationCanceledException>();
    }
}
