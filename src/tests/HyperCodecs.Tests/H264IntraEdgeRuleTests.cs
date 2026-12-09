// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Checks which neighbours intra prediction may use and how it smooths the corner sample of an 8x8 block.</summary>
public sealed class H264IntraEdgeRuleTests
{
    /// <summary>The value of the intra 4x4 kind.</summary>
    private const int IntraKind = 1;

    /// <summary>The value of the switching intra kind.</summary>
    private const int SwitchingKind = 5;

    /// <summary>The value of the inter kind.</summary>
    private const int InterKind = 6;

    /// <summary>The corner sample.</summary>
    private const int Corner = 100;

    /// <summary>The first sample above.</summary>
    private const int Top = 40;

    /// <summary>The first sample on the left.</summary>
    private const int Left = 80;

    /// <summary>The smoothed corner when both neighbours are there.</summary>
    private const int Both = 80;

    /// <summary>The smoothed corner when only the neighbour above is there.</summary>
    private const int TopOnly = 85;

    /// <summary>The smoothed corner when only the neighbour on the left is there.</summary>
    private const int LeftOnly = 95;

    /// <summary>Checks which neighbouring kinds constrained intra prediction rules out.</summary>
    /// <param name="neighbour">The kind of the neighbour.</param>
    /// <param name="current">The kind of the macroblock being predicted.</param>
    /// <param name="expected">Whether the neighbour is ruled out.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(IntraKind, IntraKind, false)]
    [Arguments(InterKind, IntraKind, true)]
    [Arguments(SwitchingKind, SwitchingKind, false)]
    [Arguments(SwitchingKind, IntraKind, true)]
    public async Task IsOffLimitsToIntra_RulesOutInterAndForeignSwitchingMacroblocks(int neighbour, int current, bool expected) =>
        await Assert.That(((H264FullKind)neighbour).IsOffLimitsToIntra((H264FullKind)current)).IsEqualTo(expected);

    /// <summary>Checks which macroblock kinds are intra and which are inter.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task IsIntra_AndIsInter_SplitTheKinds()
    {
        foreach (var kind in Enum.GetValues<H264FullKind>())
        {
            var value = (int)kind;
            await Assert.That(kind.IsIntra()).IsEqualTo(value is >= IntraKind and <= SwitchingKind);
            await Assert.That(kind.IsInter()).IsEqualTo(value >= InterKind);
        }
    }

    /// <summary>Checks the smoothing of the corner sample of an 8x8 block in the fast engine.</summary>
    /// <param name="topLeft">Whether the corner is there.</param>
    /// <param name="top">Whether the neighbour above is there.</param>
    /// <param name="left">Whether the neighbour on the left is there.</param>
    /// <param name="expected">The smoothed corner.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, true, true, 0)]
    [Arguments(true, true, true, Both)]
    [Arguments(true, true, false, TopOnly)]
    [Arguments(true, false, true, LeftOnly)]
    [Arguments(true, false, false, Corner)]
    public async Task FilterCorner_UsesTheNeighboursThatAreThere(bool topLeft, bool top, bool left, int expected) =>
        await Assert.That(H264Intra8x8.FilterCorner(new(left, top, false, topLeft), Corner, Top, Left)).IsEqualTo(expected);

    /// <summary>Checks the smoothing of the corner sample of an 8x8 block in the full engine.</summary>
    /// <param name="hasCorner">Whether the corner is there.</param>
    /// <param name="hasTop">Whether the neighbour above is there.</param>
    /// <param name="hasLeft">Whether the neighbour on the left is there.</param>
    /// <param name="expected">The smoothed corner.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, true, true, Corner)]
    [Arguments(true, true, true, Both)]
    [Arguments(true, true, false, TopOnly)]
    [Arguments(true, false, true, LeftOnly)]
    [Arguments(true, false, false, Corner)]
    public async Task FilteredCorner_UsesTheNeighboursThatAreThere(bool hasCorner, bool hasTop, bool hasLeft, int expected)
    {
        var edge = new H264FullEdge { HasCorner = hasCorner, HasTop = hasTop, HasLeft = hasLeft };
        edge.Top[0] = Top;
        edge.Left[0] = Left;
        await Assert.That(H264FullIntraPredictor.FilteredCorner(edge, Corner)).IsEqualTo(expected);
    }
}
