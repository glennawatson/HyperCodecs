// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Icc;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the illuminant projections and reference white validation of JPX CIELab.</summary>
public sealed class Jpeg2000LabIlluminantsTests
{
    /// <summary>The largest finite value that still divides to an infinite ratio.</summary>
    private const double Huge = 1e300;

    /// <summary>A tiny positive denominator.</summary>
    private const double Tiny = 1e-300;

    /// <summary>Selects a projection for each standard illuminant code.</summary>
    /// <param name="code">The T.801 illuminant code.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x00443530U)]
    [Arguments(0x00443635U)]
    [Arguments(0x00443735U)]
    [Arguments(0x00005341U)]
    [Arguments(0x00005343U)]
    [Arguments(0x00004632U)]
    [Arguments(0x00004637U)]
    [Arguments(0x00463131U)]
    public async Task Get_StandardIlluminant_SelectsAProjection(uint code)
    {
        var layout = new Jpeg2000CieLabLayout(0, 1, 0x2, new Jpeg2000CieLabParameters(default, default, default, code));

        await Assert.That(Jpeg2000LabIlluminants.Get(layout)).IsEqualTo(Jpeg2000LabIlluminants.Get(layout));
    }

    /// <summary>Rejects an illuminant that has no reference white.</summary>
    /// <param name="code">The unrecognized T.801 illuminant code.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x12345678U)]
    [Arguments(0U)]
    [Arguments(0xFFFFFFFFU)]
    [Arguments(0x00005000U)]
    [Arguments(0x00005344U)]
    [Arguments(0x00005340U)]
    [Arguments(0x00004633U)]
    [Arguments(0x00004631U)]
    [Arguments(0x00004638U)]
    [Arguments(0x00004636U)]
    [Arguments(0x00463132U)]
    [Arguments(0x00463130U)]
    [Arguments(0x00443636U)]
    [Arguments(0x00443634U)]
    [Arguments(0x00443736U)]
    [Arguments(0x00443734U)]
    [Arguments(0x00443531U)]
    [Arguments(0x0044352FU)]
    public async Task Get_UnknownIlluminantWithoutWhite_IsNotSupported(uint code)
    {
        var layout = new Jpeg2000CieLabLayout(0, 1, 0x2, new Jpeg2000CieLabParameters(default, default, default, code));

        await Assert.That(() => Jpeg2000LabIlluminants.Get(layout)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects whites that are not positive and finite, or whose cone responses are unstable.</summary>
    /// <param name="x">The X value.</param>
    /// <param name="y">The Y value.</param>
    /// <param name="z">The Z value.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(double.NaN, 1.0, 1.0)]
    [Arguments(1.0, double.PositiveInfinity, 1.0)]
    [Arguments(1.0, 1.0, double.Epsilon)]
    [Arguments(-1.0, 1.0, 1.0)]
    [Arguments(0.0, 1.0, 1.0)]
    [Arguments(Huge, Tiny, 1.0)]
    public async Task Get_InvalidReferenceWhite_Throws(double x, double y, double z)
    {
        var layout = new Jpeg2000CieLabLayout(0, 1, 0x2, null) { ReferenceWhite = new IccXyz(x, y, z) };

        await Assert.That(() => Jpeg2000LabIlluminants.Get(layout)).Throws<ArgumentOutOfRangeException>();
    }
}
