// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H265;

namespace HyperCodecs.Tests;

/// <summary>Checks that the video usability information of an H.265 sequence parameter set is skipped exactly, whatever it holds, by reading the range extension flag that follows it.</summary>
public sealed class H265VideoUsabilityInformationReaderTests
{
    /// <summary>The number of sub-layers the multi-layer cases have, less one.</summary>
    private const int SubLayers = 2;

    /// <summary>Checks that each combination of the optional fields leaves the reader at the extension that follows.</summary>
    /// <param name="mode">The name of the combination to write.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("empty")]
    [Arguments("display")]
    [Arguments("extended")]
    [Arguments("timing")]
    [Arguments("proportional")]
    [Arguments("both-buffers")]
    [Arguments("sub-picture")]
    [Arguments("low-delay")]
    [Arguments("sub-layers")]
    [Arguments("schedules")]
    public async Task Read_UsabilityInformation_EndsAtTheExtension(string mode)
    {
        var usability = Make(mode);
        var set = new H265TestSequenceParameterSet
        {
            MaximumSubLayersMinus1 = usability.MaximumSubLayersMinus1,
            Usability = usability,
            Extension = true,
            RangeExtension = true,
            RangeFlags = [true, false, false, false, false, false, false, false, false],
        };
        await Assert.That(H265SequenceParameterSetReader.Read(set.Build()).Range.TransformSkipRotation).IsTrue();
    }

    /// <summary>Makes one combination of usability fields.</summary>
    /// <param name="mode">The combination.</param>
    /// <returns>The fields.</returns>
    private static H265TestVideoUsability Make(string mode) => mode switch
    {
        "empty" => new(),
        "display" => new() { AspectRatio = 1, Overscan = true, VideoSignal = true, ChromaLocation = true, DisplayWindow = true },
        "extended" => new() { AspectRatio = H265TestVideoUsability.ExtendedAspect, VideoSignal = true, ColourDescription = true, Restriction = true },
        "timing" => new() { Timing = true },
        "proportional" => new() { Timing = true, ProportionalOrderCount = true, Decoder = true },
        "both-buffers" => new() { Timing = true, Decoder = true, NetworkBuffering = true, VideoBuffering = true, FixedGeneral = true },
        "sub-picture" => new() { Timing = true, Decoder = true, NetworkBuffering = true, SubPicture = true, FixedWithinSequence = true, ScheduleCountMinus1 = 1 },
        "low-delay" => new() { Timing = true, Decoder = true, VideoBuffering = true, LowDelay = true },
        "sub-layers" => new() { Timing = true, Decoder = true, NetworkBuffering = true, VideoBuffering = true, SubPicture = true, MaximumSubLayersMinus1 = SubLayers },
        _ => new() { Timing = true, Decoder = true, NetworkBuffering = true, ScheduleCountMinus1 = 1, MaximumSubLayersMinus1 = SubLayers, Restriction = true },
    };
}
