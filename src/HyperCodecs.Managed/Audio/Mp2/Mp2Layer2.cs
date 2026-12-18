// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Mp3;

namespace HyperCodecs.Mp2;

/// <summary>Reads the bit allocation, scale factors and samples of a layer 2 frame: three parts of twelve time steps, in groups of three.</summary>
internal static class Mp2Layer2
{
    /// <summary>The selection code whose scale factors are all different.</summary>
    private const int SeparateScalefactors = 0;

    /// <summary>The selection code whose first two parts share a scale factor.</summary>
    private const int SharedFirstTwo = 1;

    /// <summary>The selection code whose three parts share one scale factor.</summary>
    private const int SharedAll = 2;

    /// <summary>The number of values in an allocation table row, as the offset between the rows of one table.</summary>
    private const int RowValues = Mp2Tables.AllocationValues;

    /// <summary>Reads the bit allocation and the scale factor selection codes.</summary>
    /// <param name="reader">The bits after the header and its check.</param>
    /// <param name="header">The frame header.</param>
    /// <param name="kilobits">The kilobits a second of the frame, which picks the allocation table.</param>
    /// <param name="state">Receives the allocation, the table and the selection codes.</param>
    internal static void ReadAllocation(ref MostSignificantBitReader reader, in Mp3FrameHeader header, int kilobits, Mp2FrameState state)
    {
        var channels = header.Channels;
        var table = Mp2Tables.SelectTable(kilobits, channels, header.SampleRate, header.Version != MpegVersion.Mpeg1);
        var limit = Mp2Tables.SubbandLimits[table];
        var bound = Mp2Tables.BoundOf(header, limit);
        state.Table = table;
        state.SubbandLimit = limit;
        state.Bound = bound;
        state.Allocation.AsSpan().Clear();
        state.ScalefactorSelection.AsSpan().Clear();
        var bits = Mp2Tables.AllocationBits.Span.Slice(table * Mp2Tables.Subbands, Mp2Tables.Subbands);
        for (var subband = 0; subband < bound; subband++)
        {
            for (var channel = 0; channel < channels; channel++)
            {
                state.Allocation[(channel * Mp2Tables.Subbands) + subband] = (byte)reader.Read(bits[subband]);
            }
        }

        for (var subband = bound; subband < limit; subband++)
        {
            var code = (byte)reader.Read(bits[subband]);
            for (var channel = 0; channel < channels; channel++)
            {
                state.Allocation[(channel * Mp2Tables.Subbands) + subband] = code;
            }
        }

        ReadSelection(ref reader, channels, state);
    }

    /// <summary>Reads the scale factors and then the samples of the frame.</summary>
    /// <param name="reader">The bits after the bit allocation.</param>
    /// <param name="header">The frame header.</param>
    /// <param name="state">Holds the allocation and receives the subband samples.</param>
    /// <exception cref="InvalidDataException">A grouped sample code is not allowed.</exception>
    internal static void ReadSamples(ref MostSignificantBitReader reader, in Mp3FrameHeader header, Mp2FrameState state)
    {
        var channels = header.Channels;
        ReadScalefactors(ref reader, channels, state);
        for (var part = 0; part < Mp2Tables.Parts; part++)
        {
            for (var group = 0; group < Mp2Tables.PartSteps / Mp2Tables.GroupSteps; group++)
            {
                var step = (part * Mp2Tables.PartSteps) + (group * Mp2Tables.GroupSteps);
                ReadGroups(ref reader, channels, state, part, step);
            }
        }
    }

    /// <summary>Reads the scale factor selection code of each allocated subband.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="channels">The channels in the frame.</param>
    /// <param name="state">Holds the allocation and receives the codes.</param>
    private static void ReadSelection(ref MostSignificantBitReader reader, int channels, Mp2FrameState state)
    {
        for (var subband = 0; subband < state.SubbandLimit; subband++)
        {
            for (var channel = 0; channel < channels; channel++)
            {
                var index = (channel * Mp2Tables.Subbands) + subband;
                if (state.Allocation[index] != 0)
                {
                    state.ScalefactorSelection[index] = (byte)reader.Read(Mp2Tables.SelectionBits);
                }
            }
        }
    }

    /// <summary>Reads the scale factors, as many as each subband's selection code says it codes.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="channels">The channels in the frame.</param>
    /// <param name="state">Holds the allocation and selection codes and receives the scale factors.</param>
    private static void ReadScalefactors(ref MostSignificantBitReader reader, int channels, Mp2FrameState state)
    {
        for (var subband = 0; subband < state.SubbandLimit; subband++)
        {
            for (var channel = 0; channel < channels; channel++)
            {
                var index = (channel * Mp2Tables.Subbands) + subband;
                if (state.Allocation[index] == 0)
                {
                    continue;
                }

                var target = state.Scalefactors.AsSpan(index * Mp2Tables.Parts, Mp2Tables.Parts);
                ReadSubbandScalefactors(ref reader, state.ScalefactorSelection[index], target);
            }
        }
    }

    /// <summary>Reads the scale factors of one subband of one channel.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="selection">The selection code.</param>
    /// <param name="target">Receives a scale factor index for each part.</param>
    private static void ReadSubbandScalefactors(ref MostSignificantBitReader reader, int selection, Span<byte> target)
    {
        target[0] = (byte)reader.Read(Mp2Tables.ScalefactorBits);
        if (selection == SeparateScalefactors)
        {
            target[1] = (byte)reader.Read(Mp2Tables.ScalefactorBits);
            target[Mp2Tables.Parts - 1] = (byte)reader.Read(Mp2Tables.ScalefactorBits);
            return;
        }

        if (selection == SharedAll)
        {
            target[1] = target[0];
            target[Mp2Tables.Parts - 1] = target[0];
            return;
        }

        target[Mp2Tables.Parts - 1] = (byte)reader.Read(Mp2Tables.ScalefactorBits);
        target[1] = selection == SharedFirstTwo ? target[0] : target[Mp2Tables.Parts - 1];
    }

    /// <summary>Reads the groups of three samples of every subband for three time steps.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="channels">The channels in the frame.</param>
    /// <param name="state">Holds the allocation and scale factors and receives the samples.</param>
    /// <param name="part">The part of the frame, which picks the scale factor.</param>
    /// <param name="step">The first time step of the group.</param>
    private static void ReadGroups(ref MostSignificantBitReader reader, int channels, Mp2FrameState state, int part, int step)
    {
        for (var subband = 0; subband < state.Bound; subband++)
        {
            for (var channel = 0; channel < channels; channel++)
            {
                ReadGroup(ref reader, state, new(subband, part, step), channel, 1);
            }
        }

        for (var subband = state.Bound; subband < state.SubbandLimit; subband++)
        {
            ReadGroup(ref reader, state, new(subband, part, step), 0, channels);
        }
    }

    /// <summary>Reads one group of three samples and stores it for one channel or for all the channels that share it.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="state">Holds the allocation and scale factors and receives the samples.</param>
    /// <param name="place">Where the group is in the frame.</param>
    /// <param name="firstChannel">The first channel the group is for.</param>
    /// <param name="channelCount">The channels the group is for.</param>
    private static void ReadGroup(ref MostSignificantBitReader reader, Mp2FrameState state, Mp2GroupPlace place, int firstChannel, int channelCount)
    {
        var allocation = state.Allocation[(firstChannel * Mp2Tables.Subbands) + place.Subband];
        if (allocation == 0)
        {
            return;
        }

        var quantizationClass = Mp2Tables.AllocationClasses.Span[(((state.Table * Mp2Tables.Subbands) + place.Subband) * RowValues) + allocation];
        ReadCodes(ref reader, quantizationClass, state.Codes);
        var half = Mp2Tables.ClassSteps[quantizationClass] >> 1;
        var scale = Mp2Tables.LevelScales.Span[quantizationClass];
        for (var channel = firstChannel; channel < firstChannel + channelCount; channel++)
        {
            var index = (channel * Mp2Tables.Subbands) + place.Subband;
            var gain = scale * Mp2Tables.Scalefactors.Span[state.Scalefactors[(index * Mp2Tables.Parts) + place.Part]];
            var first = (channel * Mp2Tables.ChannelSamples) + (place.Step * Mp2Tables.Subbands) + place.Subband;
            for (var offset = 0; offset < Mp2Tables.GroupSteps; offset++)
            {
                state.Samples[first + (offset * Mp2Tables.Subbands)] = (state.Codes[offset] - half) * gain;
            }
        }
    }

    /// <summary>Reads the three whole number codes of a group, which a grouped class packs into one code.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="quantizationClass">The class.</param>
    /// <param name="codes">Receives the three codes.</param>
    /// <exception cref="InvalidDataException">A grouped code is larger than the steps allow.</exception>
    private static void ReadCodes(ref MostSignificantBitReader reader, int quantizationClass, Span<int> codes)
    {
        var bits = Mp2Tables.ClassBits[quantizationClass];
        if (!Mp2Tables.IsGrouped(quantizationClass))
        {
            for (var index = 0; index < codes.Length; index++)
            {
                codes[index] = (int)reader.Read(bits);
            }

            return;
        }

        var steps = Mp2Tables.ClassSteps[quantizationClass];
        var packed = (int)reader.Read(bits);
        if (packed >= steps * steps * steps)
        {
            throw new InvalidDataException("The grouped sample code is not valid.");
        }

        codes[0] = packed % steps;
        packed /= steps;
        codes[1] = packed % steps;
        codes[Mp2Tables.GroupSteps - 1] = packed / steps;
    }
}
