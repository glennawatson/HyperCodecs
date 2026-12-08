// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks flexible macroblock ordering, arbitrary slice order and redundant slices.</summary>
public sealed partial class H264FullDecoderTests
{
    /// <summary>The number of macroblocks of the default frame.</summary>
    private const int GroupedMacroblocks = 4;

    /// <summary>The seed added to a macroblock address to make its samples.</summary>
    private const int GroupSeed = 40;

    /// <summary>The map type that alternates runs of macroblocks.</summary>
    private const int InterleavedMap = 0;

    /// <summary>The map type that scatters the macroblocks like a chess board.</summary>
    private const int DispersedMap = 1;

    /// <summary>The map type that makes rectangles over a background.</summary>
    private const int ForegroundMap = 2;

    /// <summary>The map type that grows outwards from the centre.</summary>
    private const int BoxOutMap = 3;

    /// <summary>The map type that splits the picture in raster order.</summary>
    private const int RasterMap = 4;

    /// <summary>The map type that splits the picture in column order.</summary>
    private const int WipeMap = 5;

    /// <summary>The map type that names the group of every macroblock.</summary>
    private const int ExplicitMap = 6;

    /// <summary>A picture split into two slice groups.</summary>
    private const int TwoGroups = 2;

    /// <summary>A picture split into three slice groups.</summary>
    private const int ThreeGroups = 3;

    /// <summary>One macroblock moved from the first group to the second.</summary>
    private const int OneStep = 1;

    /// <summary>Two macroblocks moved from the first group to the second.</summary>
    private const int TwoSteps = 2;

    /// <summary>Checks the slice groups of map type 0, which alternates runs of macroblocks.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SliceGroups_Interleaved_PlaceMacroblocksByRuns()
    {
        var pictureParameterSet = new H264TestPictureParameterSet { SliceGroupCount = TwoGroups, SliceGroupMapType = InterleavedMap, RunLengthsMinusOne = [0, 0] };
        await AssertGroupedFrame(pictureParameterSet, "ABAB", 0);
    }

    /// <summary>Checks the slice groups of map type 1, which scatters the macroblocks like a chess board.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SliceGroups_Dispersed_PlaceMacroblocksLikeAChessBoard()
    {
        var pictureParameterSet = new H264TestPictureParameterSet { SliceGroupCount = TwoGroups, SliceGroupMapType = DispersedMap };
        await AssertGroupedFrame(pictureParameterSet, "ABBA", 0);
    }

    /// <summary>Checks the slice groups of map type 2, which are rectangles over a background.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SliceGroups_Foreground_PlaceTheRectangleAndTheBackground()
    {
        var pictureParameterSet = new H264TestPictureParameterSet { SliceGroupCount = TwoGroups, SliceGroupMapType = ForegroundMap, TopLeft = [1], BottomRight = [GroupedMacroblocks - 1] };
        await AssertGroupedFrame(pictureParameterSet, "BABA", 0);
    }

    /// <summary>Checks the slice groups of map type 3, which grow outwards from the centre.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SliceGroups_BoxOut_GrowFromTheCentre()
    {
        var pictureParameterSet = new H264TestPictureParameterSet { SliceGroupCount = TwoGroups, SliceGroupMapType = BoxOutMap };
        await AssertGroupedFrame(pictureParameterSet, "BBBA", OneStep);
    }

    /// <summary>Checks the slice groups of map type 3 going the other way round, which start from the top left.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SliceGroups_BoxOutReversed_GrowFromTheCentreTheOtherWay()
    {
        var pictureParameterSet = new H264TestPictureParameterSet { SliceGroupCount = TwoGroups, SliceGroupMapType = BoxOutMap, ChangeDirection = true };
        await AssertGroupedFrame(pictureParameterSet, "ABAB", TwoSteps);
    }

    /// <summary>Checks the slice groups of map type 4, which split the picture in raster order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SliceGroups_RasterScan_SplitInRasterOrder()
    {
        var pictureParameterSet = new H264TestPictureParameterSet { SliceGroupCount = TwoGroups, SliceGroupMapType = RasterMap };
        await AssertGroupedFrame(pictureParameterSet, "AABB", TwoSteps);
    }

    /// <summary>Checks the slice groups of map type 4 with the direction flag set, which swaps the groups.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SliceGroups_RasterScanReversed_SwapTheGroups()
    {
        var pictureParameterSet = new H264TestPictureParameterSet { SliceGroupCount = TwoGroups, SliceGroupMapType = RasterMap, ChangeDirection = true };
        await AssertGroupedFrame(pictureParameterSet, "BBBA", OneStep);
    }

    /// <summary>Checks the slice groups of map type 5, which split the picture in column order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SliceGroups_Wipe_SplitInColumnOrder()
    {
        var pictureParameterSet = new H264TestPictureParameterSet { SliceGroupCount = TwoGroups, SliceGroupMapType = WipeMap };
        await AssertGroupedFrame(pictureParameterSet, "ABAB", TwoSteps);
    }

    /// <summary>Checks the slice groups of map type 6, which name the group of every macroblock.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SliceGroups_Explicit_UseTheGivenGroups()
    {
        var pictureParameterSet = new H264TestPictureParameterSet { SliceGroupCount = TwoGroups, SliceGroupMapType = ExplicitMap, GroupIdentifiers = IdentifiersOf("ABBA") };
        await AssertGroupedFrame(pictureParameterSet, "ABBA", 0);
    }

    /// <summary>Checks that three slice groups of map type 6 use two bits for each group.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SliceGroups_ExplicitWithThreeGroups_UseTwoBitsEach()
    {
        var pictureParameterSet = new H264TestPictureParameterSet { SliceGroupCount = ThreeGroups, SliceGroupMapType = ExplicitMap, GroupIdentifiers = IdentifiersOf("CABC") };
        await AssertGroupedFrame(pictureParameterSet, "CABC", 0);
    }

    /// <summary>Checks that slices may arrive in any order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SliceGroups_SlicesInAnyOrder_StillDecode()
    {
        var pictureParameterSet = new H264TestPictureParameterSet { SliceGroupCount = TwoGroups, SliceGroupMapType = InterleavedMap, RunLengthsMinusOne = [0, 0] };
        await AssertGroupedFrame(pictureParameterSet, "ABAB", 0, reverse: true);
    }

    /// <summary>Checks that a slice that is a redundant copy of the picture is ignored.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RedundantSlice_IsIgnored()
    {
        var sequenceParameterSet = ExtendedSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet { RedundantPictureCountPresent = true };
        var primary = new H264TestSlice
        { IsInstantaneousDecodingRefresh = true, Macroblocks = Seeds(FirstSeed, sequenceParameterSet.FrameMacroblocks) }.Build(sequenceParameterSet, pictureParameterSet);
        var redundant = new H264TestSlice
        { IsInstantaneousDecodingRefresh = true, RedundantPictureCount = 1, Macroblocks = Seeds(SecondSeed, sequenceParameterSet.FrameMacroblocks) }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, [.. primary, .. redundant]);

        await Assert.That(frames).Count().IsEqualTo(1);
        await Assert.That(ImageOf(sequenceParameterSet, FirstSeed).Matches(frames[0])).IsTrue();
    }

    /// <summary>Makes the sequence parameter set of the Extended profile.</summary>
    /// <returns>The settings.</returns>
    internal static H264TestSequenceParameterSet ExtendedSequenceParameterSet() => new() { ProfileIndicator = H264TestSequenceParameterSet.ExtendedProfile };

    /// <summary>Turns a layout of letters into the slice group of each macroblock.</summary>
    /// <param name="layout">One letter for each macroblock: A for the first slice group, B for the second and so on.</param>
    /// <returns>The slice group numbers.</returns>
    private static int[] IdentifiersOf(string layout) => [.. layout.Select(static letter => letter - 'A')];

    /// <summary>Decodes a frame written as one slice per slice group and checks where the macroblocks went.</summary>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="layout">One letter for each macroblock: A for the first slice group, B for the second and so on. The slices are sent in that order.</param>
    /// <param name="changeCycle">The slice group change cycle.</param>
    /// <param name="reverse">Whether to send the slices in reverse order.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static Task AssertGroupedFrame(H264TestPictureParameterSet pictureParameterSet, string layout, int changeCycle, bool reverse = false) =>
        AssertGroupedFrame(ExtendedSequenceParameterSet(), pictureParameterSet, layout, changeCycle, reverse);

    /// <summary>Decodes a frame written as one slice per slice group and checks where the macroblocks went.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="layout">One letter for each macroblock: A for the first slice group, B for the second and so on. The slices are sent in that order.</param>
    /// <param name="changeCycle">The slice group change cycle.</param>
    /// <param name="reverse">Whether to send the slices in reverse order.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertGroupedFrame(H264TestSequenceParameterSet sequenceParameterSet, H264TestPictureParameterSet pictureParameterSet, string layout, int changeCycle, bool reverse)
    {
        var expected = new H264TestImage(sequenceParameterSet.Width, sequenceParameterSet.Height);
        var units = new List<byte[][]>();
        foreach (var group in layout.Distinct().Order())
        {
            var addresses = Enumerable.Range(0, layout.Length).Where(address => layout[address] == group).ToArray();
            var seeds = addresses.Select(static address => GroupSeed + address).ToArray();
            units.Add(new H264TestSlice
            { IsInstantaneousDecodingRefresh = true, FirstMacroblock = addresses[0], ChangeCycle = changeCycle, Macroblocks = seeds }.Build(sequenceParameterSet, pictureParameterSet));
            foreach (var address in addresses)
            {
                expected.PutFrameMacroblock(GroupSeed + address, address % sequenceParameterSet.WidthMacroblocks, address / sequenceParameterSet.WidthMacroblocks);
            }
        }

        if (reverse)
        {
            units.Reverse();
        }

        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, [.. units.SelectMany(static slice => slice)]);
        await Assert.That(frames).Count().IsEqualTo(1);
        await Assert.That(expected.Matches(frames[0])).IsTrue();
    }
}
