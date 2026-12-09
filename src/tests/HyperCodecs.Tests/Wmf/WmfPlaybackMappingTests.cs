// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.Wmf.WmfTestFile;

namespace HyperCodecs.Tests.Wmf;

/// <summary>Checks the window, viewport and map mode records.</summary>
public sealed class WmfPlaybackMappingTests
{
    /// <summary>The map mode with positive device axes at the default scale.</summary>
    private const int TextMode = 0x01;

    /// <summary>The map mode with a fixed physical unit.</summary>
    private const int LowMetricMode = 0x02;

    /// <summary>The map mode with equal scales on both axes.</summary>
    private const int IsotropicMode = 0x07;

    /// <summary>The map mode with independent scales.</summary>
    private const int AnisotropicMode = 0x08;

    /// <summary>The largest signed 16-bit offset.</summary>
    private const int LargestOffset = short.MaxValue;

    /// <summary>The smallest signed 16-bit offset.</summary>
    private const int SmallestOffset = short.MinValue;

    /// <summary>The number of offset records that overflow a 32-bit origin.</summary>
    private const int OverflowingRecords = 0x1_0004;

    /// <summary>The scale of the doubled mapping.</summary>
    private const int Doubled = 0x02;

    /// <summary>The window and viewport extent that halves the page.</summary>
    private const int HalfPage = Side / 0x02;

    /// <summary>The column of the sample point.</summary>
    private const int SampleColumn = 0x03;

    /// <summary>Accepts the supported map modes.</summary>
    /// <param name="mode">The map mode.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(TextMode)]
    [Arguments(IsotropicMode)]
    [Arguments(AnisotropicMode)]
    public async Task Render_SupportedMapMode_IsAccepted(int mode, CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Record(SetMapMode, mode), Pixel(RedColor, 1, 1)), cancellationToken);

        await Assert.That(At(pixels, 1, 1)).IsEqualTo(RedPixel);
    }

    /// <summary>Refuses map modes with fixed physical units.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_PhysicalMapMode_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var file = Simple(Record(SetMapMode, LowMetricMode));

        await Assert.That(() => Render(file, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Moves the window and viewport origins.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_OriginRecords_ShiftThePoint(CancellationToken cancellationToken)
    {
        var pixels = Render(
            Simple(
                Record(SetWindowOrigin, 1, Doubled),
                Record(SetViewportOrigin, Doubled, 1),
                Pixel(RedColor, Doubled + 1, 1 + 1)),
            cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(1);
        await Assert.That(At(pixels, 1 + 1, Doubled + 1)).IsEqualTo(RedPixel);
    }

    /// <summary>Moves the window and viewport origins by relative offsets.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_OffsetRecords_ShiftThePoint(CancellationToken cancellationToken)
    {
        var pixels = Render(
            Simple(
                Record(OffsetWindowOrigin, 1, 1),
                Record(OffsetViewportOrigin, Doubled, Doubled),
                Pixel(RedColor, SampleColumn, SampleColumn)),
            cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(1);
        await Assert.That(At(pixels, SampleColumn + 1, SampleColumn + 1)).IsEqualTo(RedPixel);
    }

    /// <summary>Scales logical points through the window and viewport extents.</summary>
    /// <param name="function">The extent function.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(SetWindowExtent)]
    [Arguments(SetViewportExtent)]
    public async Task Render_ExtentRecords_ScaleThePoint(ushort function, CancellationToken cancellationToken)
    {
        var extent = function == SetWindowExtent ? HalfPage : Side * Doubled;
        var pixels = Render(Simple(Record(function, extent, extent), Pixel(RedColor, 1, 1)), cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(1);
        await Assert.That(At(pixels, Doubled, Doubled)).IsEqualTo(RedPixel);
    }

    /// <summary>Refuses an extent with a zero axis.</summary>
    /// <param name="function">The extent function.</param>
    /// <param name="height">The height operand.</param>
    /// <param name="width">The width operand.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(SetWindowExtent, 0, Side)]
    [Arguments(SetWindowExtent, Side, 0)]
    [Arguments(SetViewportExtent, 0, Side)]
    [Arguments(SetViewportExtent, Side, 0)]
    public async Task Render_ZeroExtent_ThrowsInvalidData(ushort function, int height, int width, CancellationToken cancellationToken)
    {
        var file = Simple(Line(0, 0), Record(function, height, width));

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Uses the smaller scale on both axes in isotropic mode and each scale in anisotropic mode.</summary>
    /// <param name="mode">The map mode.</param>
    /// <param name="expectedColumn">The column the sample point maps to.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(IsotropicMode, SampleColumn)]
    [Arguments(AnisotropicMode, SampleColumn * Doubled)]
    public async Task Render_UnequalExtents_FollowTheMapMode(int mode, int expectedColumn, CancellationToken cancellationToken)
    {
        var pixels = Render(
            Simple(
                Line(0, 0),
                Record(SetMapMode, mode),
                Record(SetWindowExtent, HalfPage, HalfPage),
                Record(SetViewportExtent, HalfPage, Side),
                Pixel(RedColor, SampleColumn, SampleColumn)),
            cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(1);
        await Assert.That(At(pixels, expectedColumn, SampleColumn)).IsEqualTo(RedPixel);
    }

    /// <summary>Keeps a mirrored rectangle between its mapped edges.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_MirroredViewport_OrdersTheRectangleEdges(CancellationToken cancellationToken)
    {
        var pixels = Render(
            Simple(
                Record(SetViewportOrigin, 0, Side - 1),
                Record(SetViewportExtent, Side, -Side),
                Shape(Rectangle, 1, 1, HalfPage, HalfPage)),
            cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(SampleColumn * SampleColumn);
        await Assert.That(At(pixels, HalfPage, Doubled)).IsEqualTo(WhitePixel);
    }

    /// <summary>Scales the page when the output is larger than the natural size.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_LargerOutput_ScalesThePoint(CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Pixel(RedColor, 1, 1)), Side * Doubled, Side * Doubled, cancellationToken);

        await Assert.That(At(pixels, Doubled, Doubled, Side * Doubled)).IsEqualTo(RedPixel);
    }

    /// <summary>Refuses origin offsets that overflow a signed 32-bit coordinate.</summary>
    /// <param name="offset">The relative offset of each record.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(LargestOffset)]
    [Arguments(SmallestOffset)]
    public async Task Render_OffsetsOverflowingTheOrigin_ThrowsInvalidData(int offset, CancellationToken cancellationToken)
    {
        var records = Enumerable.Repeat(Record(OffsetWindowOrigin, 0, offset), OverflowingRecords).ToArray();
        var file = Simple(records);

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }
}
