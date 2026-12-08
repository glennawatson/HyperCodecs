// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks the source-over blend.</summary>
public sealed class SvgRasterTests
{
    /// <summary>The alpha of a pixel that two of four samples cover.</summary>
    private const byte HalfAlpha = 0x80;

    /// <summary>The backdrop that must survive.</summary>
    private static readonly byte[] Backdrop = [9, 8, 7, 0];

    /// <summary>The pixel after an opaque replacement.</summary>
    private static readonly byte[] Replaced = [1, 2, 3, 0xFF];

    /// <summary>Leaves the backdrop alone for an empty mask, zero opacity or a fully transparent result.</summary>
    /// <param name="mask">The covered lanes.</param>
    /// <param name="opacity">The paint opacity.</param>
    /// <param name="alpha">The source alpha.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0U, 1F, (byte)255)]
    [Arguments(SvgSamples.AllLanes, 0F, (byte)255)]
    [Arguments(SvgSamples.AllLanes, 1F, (byte)0)]
    public async Task Over_NothingVisible_KeepsTheBackdrop(uint mask, float opacity, byte alpha)
    {
        var target = Backdrop.ToArray();

        SvgRaster.Over(target, new(1, 0x02, 0x03, alpha), opacity, mask);

        await Assert.That(target).IsEquivalentTo(Backdrop);
    }

    /// <summary>Replaces the backdrop for a full opaque cover and blends otherwise.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Over_OpaqueAndPartial_ReplacesOrBlends()
    {
        var full = new byte[] { 9, 8, 7, 6 };
        var half = new byte[] { 0, 0, 0, 0 };

        SvgRaster.Over(full, new(1, 0x02, 0x03, byte.MaxValue), 1, SvgSamples.AllLanes);
        SvgRaster.Over(half, new(0xC8, 0x64, 0x32, byte.MaxValue), 1, 0x3);

        await Assert.That(full).IsEquivalentTo(Replaced);
        await Assert.That(half[3]).IsEqualTo(HalfAlpha);
    }
}
