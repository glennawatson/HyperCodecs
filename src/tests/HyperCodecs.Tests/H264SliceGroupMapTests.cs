// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Checks how the full engine maps the slice groups of map units onto the macroblocks of frames, fields and pairs.</summary>
public sealed class H264SliceGroupMapTests
{
    /// <summary>The map type that names the slice group of each map unit.</summary>
    private const int ExplicitMap = 6;

    /// <summary>The number of slice groups.</summary>
    private const int Groups = 2;

    /// <summary>Checks the map of a frame, a field and a frame of macroblock pairs of an interlaced stream, and that map units the table does not name are in group 0.</summary>
    /// <param name="field">Whether the picture is a field.</param>
    /// <param name="pairs">Whether the macroblocks of the frame are in pairs.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    public async Task Build_OfAnInterlacedStream_MapsEveryMacroblockToAGroup(bool field, bool pairs)
    {
        var sequenceParameterSet = H264SequenceParameterSetReader.Read(new H264TestSequenceParameterSet { FrameMacroblocksOnly = false, MacroblockAdaptiveFrameField = pairs }.BuildPayload());
        var groups = new H264SliceGroups(Groups, ExplicitMap, [], [], [], false, 0, [1]);
        var mapUnits = Array.Empty<int>();
        var map = Array.Empty<int>();
        var count = H264FullSliceGroupMap.Build(sequenceParameterSet, groups, 0, field, pairs, ref mapUnits, ref map);

        var rows = field ? sequenceParameterSet.HeightInMacroblocks >> 1 : sequenceParameterSet.HeightInMacroblocks;
        var expected = sequenceParameterSet.WidthInMacroblocks * rows;
        await Assert.That(count).IsEqualTo(expected);
        await Assert.That(map[0]).IsEqualTo(1);
        await Assert.That(map[count - 1]).IsEqualTo(0);
    }
}
