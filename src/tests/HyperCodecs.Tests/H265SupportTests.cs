// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H265;

namespace HyperCodecs.Tests;

/// <summary>Checks that the H.265 decoder refuses the coding tools it does not implement and accepts the ones it does.</summary>
public sealed class H265SupportTests
{
    /// <summary>The chroma format of 4:4:4, which may use separate colour planes.</summary>
    private const int Yuv444 = 3;

    /// <summary>The position of the extended precision flag among the range extension flags.</summary>
    private const int ExtendedPrecisionFlag = 4;

    /// <summary>The position of the bypass alignment flag among the range extension flags.</summary>
    private const int BypassAlignmentFlag = 8;

    /// <summary>Checks that a sequence parameter set is accepted or refused according to the tools it uses.</summary>
    /// <param name="tool">The tool: none, extended, alignment or planes.</param>
    /// <param name="supported">Whether the decoder accepts it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("none", true)]
    [Arguments("extended", false)]
    [Arguments("alignment", false)]
    [Arguments("planes", false)]
    public async Task Check_SequenceParameterSet_AcceptsOnlySupportedTools(string tool, bool supported)
    {
        var flags = new bool[9];
        flags[ExtendedPrecisionFlag] = tool == "extended";
        flags[BypassAlignmentFlag] = tool == "alignment";
        var written = new H265TestSequenceParameterSet { Extension = true, RangeExtension = true, RangeFlags = flags, ChromaFormat = tool == "planes" ? Yuv444 : 1, SeparatePlanes = tool == "planes" };
        var set = H265SequenceParameterSetReader.Read(written.Build());
        if (supported)
        {
            H265Support.Check(set);
            return;
        }

        await Assert.That(() => H265Support.Check(set)).Throws<NotSupportedException>();
    }

    /// <summary>Checks that a picture parameter set with cross-component prediction is refused and one without is accepted.</summary>
    /// <param name="crossComponent">Whether the set uses cross-component prediction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Check_PictureParameterSet_RefusesCrossComponentPrediction(bool crossComponent)
    {
        var set = H265PictureParameterSetReader.Read(new H265TestPictureParameterSet { Extension = true, RangeExtension = true, CrossComponent = crossComponent }.Build());
        if (!crossComponent)
        {
            H265Support.Check(set);
            return;
        }

        await Assert.That(() => H265Support.Check(set)).Throws<NotSupportedException>();
    }
}
