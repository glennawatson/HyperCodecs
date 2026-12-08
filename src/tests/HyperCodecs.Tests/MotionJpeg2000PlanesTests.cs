// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;
using HyperCodecs.Mjpeg;

namespace HyperCodecs.Tests;

/// <summary>Tests how Motion JPEG 2000 planes are matched to a video layout.</summary>
public sealed class MotionJpeg2000PlanesTests
{
    /// <summary>The width and height of the test planes.</summary>
    private const int Side = 4;

    /// <summary>The precision of an ordinary plane.</summary>
    private const int EightBits = 8;

    /// <summary>A precision wider than video frames hold.</summary>
    private const int TwentyBits = 20;

    /// <summary>The colour code that declares video luma and chroma.</summary>
    private const uint VideoLumaChroma = 22;

    /// <summary>A colour code that no layout knows.</summary>
    private const uint UnknownColor = 5;

    /// <summary>The number of colour planes.</summary>
    private const int ColorPlanes = 3;

    /// <summary>Checks that planes wider than sixteen bits are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetLayout_PlanesDeeperThanSixteenBits_ThrowsNotSupported()
    {
        var planes = Planes(1, TwentyBits);
        await Assert.That(() => MotionJpeg2000Planes.GetLayout(planes, 0)).Throws<NotSupportedException>();
    }

    /// <summary>Checks which colour codes make planes red, green and blue, luma and chroma, or are refused.</summary>
    /// <param name="color">The colour code.</param>
    /// <param name="spacing">The spacing of the second and third planes.</param>
    /// <param name="expected">Whether the planes are red, green and blue; null when the layout is refused.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0U, 1, true)]
    [Arguments(0U, 2, false)]
    [Arguments(VideoLumaChroma, 1, false)]
    [Arguments(VideoLumaChroma, 2, false)]
    [Arguments(UnknownColor, 1, null)]
    public async Task GetLayout_ColorCode_ChoosesTheLayout(uint color, int spacing, bool? expected)
    {
        var planes = Planes(spacing, EightBits);
        if (expected is null)
        {
            await Assert.That(() => MotionJpeg2000Planes.GetLayout(planes, color)).Throws<NotSupportedException>();
            return;
        }

        await Assert.That(MotionJpeg2000Planes.GetLayout(planes, color).RedGreenBlue).IsEqualTo(expected.Value);
    }

    /// <summary>Checks that a first plane that is not at full resolution is refused.</summary>
    /// <param name="horizontal">The horizontal spacing of the first plane.</param>
    /// <param name="vertical">The vertical spacing of the first plane.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(2, 1)]
    [Arguments(1, 2)]
    public async Task GetLayout_SubsampledFirstPlane_ThrowsNotSupported(int horizontal, int vertical)
    {
        var planes = Planes(1, EightBits);
        var precision = new Jpeg2000SamplePrecision(EightBits, false);
        planes[0] = new(new(Side, Side), 0, 0, 0, horizontal, vertical, precision);
        await Assert.That(() => MotionJpeg2000Planes.GetLayout(planes, 0)).Throws<NotSupportedException>();
    }

    /// <summary>Makes three planes.</summary>
    /// <param name="spacing">The spacing of the second and third planes.</param>
    /// <param name="bits">The precision of each plane.</param>
    /// <returns>The planes.</returns>
    private static Jpeg2000ComponentPlane[] Planes(int spacing, int bits)
    {
        var full = new ImageSize(Side, Side);
        var chroma = new ImageSize(Side / spacing, Side / spacing);
        var precision = new Jpeg2000SamplePrecision(bits, false);
        return
        [
            new(full, 0, 0, 0, 1, 1, precision),
            new(chroma, Side * Side, 0, 0, spacing, spacing, precision),
            new(chroma, Side * Side * ColorPlanes, 0, 0, spacing, spacing, precision),
        ];
    }
}
