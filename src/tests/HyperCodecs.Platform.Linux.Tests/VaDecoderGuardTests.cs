// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H264;
using HyperCodecs.H265;
using HyperCodecs.Platform.Video;
using HyperCodecs.Platform.Video.VaApi;

namespace HyperCodecs.Tests;

/// <summary>Checks the parts of the VA-API decoders that need no graphics hardware.</summary>
public sealed class VaDecoderGuardTests
{
    /// <summary>The number of scaling lists of each size VA-API takes for 4x4 blocks.</summary>
    private const int Lists4x4 = 6;

    /// <summary>The weights of a 4x4 list.</summary>
    private const int Entries4x4 = 16;

    /// <summary>The number of 8x8 lists VA-API takes.</summary>
    private const int Lists8x8 = 2;

    /// <summary>The weights of an 8x8 list.</summary>
    private const int Entries8x8 = 64;

    /// <summary>The reference state of a picture that is a short-term reference.</summary>
    private const int ShortTerm = 1;

    /// <summary>A 4x4 weight the zigzag order moves.</summary>
    private const int Checked4x4 = 14;

    /// <summary>An 8x8 weight the zigzag order moves.</summary>
    private const int Checked8x8 = 2;

    /// <summary>A failure is the reason only when there is no decoder.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ReasonWhenMissing_DependsOnTheDecoder()
    {
        using var decoder = VideoDecoders.Create(VaTestStreams.VideoTrack(VaTestStreams.H264File));
        DecoderFailure failure = new("step", 1);

        await Assert.That(failure.ReasonWhenMissing(decoder)).IsNull();
        await Assert.That(failure.ReasonWhenMissing(null)).IsEqualTo(failure.ToString());
    }

    /// <summary>Each weight of each scaling list is written where the zigzag order puts it.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task WriteScaling_ZigzagLists_AreWrittenInRasterOrder()
    {
        var block = new VaBlock(VaH264Layout.MatrixSize);
        H264ScalingLists scaling = new(Lists(Lists4x4, Entries4x4), Lists(Lists8x8, Entries8x8));

        VaApiH264Decoder.WriteScaling(block, scaling);

        const int LastList4x4 = VaH264Layout.Lists4x4 + ((Lists4x4 - 1) * Entries4x4);
        const int LastList8x8 = VaH264Layout.Lists8x8 + ((Lists8x8 - 1) * Entries8x8);
        await Assert.That(block.Bytes[LastList4x4 + H264Tables.ZigZag4x4[Checked4x4]]).IsEqualTo(scaling.Lists4x4[Lists4x4 - 1][Checked4x4]);
        await Assert.That(block.Bytes[LastList8x8 + H264Tables.ZigZag8x8[Checked8x8]]).IsEqualTo(scaling.Lists8x8[Lists8x8 - 1][Checked8x8]);
    }

    /// <summary>Only the pictures still marked as references are offered to the hardware.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CollectReferences_SkipsPicturesThatAreNotReferences()
    {
        var sequence = Required.Value(H265Decoder.ReadFirstSequenceParameterSet(VaTestStreams.VideoTrack(VaTestStreams.H265File)));
        H265Picture unused = new(sequence);
        H265Picture used = new(sequence) { ReferenceState = ShortTerm };
        List<H265Picture> references = [unused];

        VaApiH265Hardware.CollectReferences([unused, used], references);

        await Assert.That(references.Count).IsEqualTo(1);
        await Assert.That(references[0]).IsSameReferenceAs(used);
    }

    /// <summary>Makes scaling lists whose weights differ from their neighbours.</summary>
    /// <param name="count">The number of lists.</param>
    /// <param name="length">The weights of each.</param>
    /// <returns>The lists.</returns>
    private static byte[][] Lists(int count, int length)
    {
        var lists = new byte[count][];
        for (var list = 0; list < count; list++)
        {
            lists[list] = new byte[length];
            for (var index = 0; index < length; index++)
            {
                lists[list][index] = (byte)(list + index + 1);
            }
        }

        return lists;
    }
}
