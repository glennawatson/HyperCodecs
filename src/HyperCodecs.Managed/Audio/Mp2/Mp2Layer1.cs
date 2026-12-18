// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;
using HyperCodecs.Mp3;

namespace HyperCodecs.Mp2;

/// <summary>Reads the bit allocation, scale factors and samples of a layer 1 frame: 12 time steps of 32 subbands.</summary>
internal static class Mp2Layer1
{
    /// <summary>Reads the bit allocation of every subband.</summary>
    /// <param name="reader">The bits after the header and its check.</param>
    /// <param name="header">The frame header.</param>
    /// <param name="state">Receives the allocation.</param>
    /// <exception cref="InvalidDataException">An allocation code is not allowed.</exception>
    internal static void ReadAllocation(ref MostSignificantBitReader reader, in Mp3FrameHeader header, Mp2FrameState state)
    {
        var channels = header.Channels;
        var bound = Mp2Tables.BoundOf(header, Mp2Tables.Subbands);
        state.Table = 0;
        state.SubbandLimit = Mp2Tables.Subbands;
        state.Bound = bound;
        var allocation = state.Allocation.AsSpan();
        allocation.Clear();
        for (var subband = 0; subband < bound; subband++)
        {
            for (var channel = 0; channel < channels; channel++)
            {
                allocation[(channel * Mp2Tables.Subbands) + subband] = ReadAllocationCode(ref reader);
            }
        }

        for (var subband = bound; subband < Mp2Tables.Subbands; subband++)
        {
            var code = ReadAllocationCode(ref reader);
            for (var channel = 0; channel < channels; channel++)
            {
                allocation[(channel * Mp2Tables.Subbands) + subband] = code;
            }
        }
    }

    /// <summary>Reads the scale factors and then the samples of the frame.</summary>
    /// <param name="reader">The bits after the bit allocation.</param>
    /// <param name="header">The frame header.</param>
    /// <param name="state">Holds the allocation and receives the subband samples.</param>
    internal static void ReadSamples(ref MostSignificantBitReader reader, in Mp3FrameHeader header, Mp2FrameState state)
    {
        ReadGains(ref reader, header.Channels, state);
        for (var step = 0; step < Mp2Tables.Layer1Steps; step++)
        {
            ReadStep(ref reader, header.Channels, state, step);
        }
    }

    /// <summary>Reads one allocation code.</summary>
    /// <param name="reader">The bits.</param>
    /// <returns>The code.</returns>
    /// <exception cref="InvalidDataException">The code is 15, which is not allowed.</exception>
    private static byte ReadAllocationCode(ref MostSignificantBitReader reader)
    {
        var code = (int)reader.Read(Mp2Tables.Layer1AllocationBits);
        if (code == Mp2Tables.Layer1InvalidAllocation)
        {
            throw new InvalidDataException("The layer 1 bit allocation is not valid.");
        }

        return (byte)code;
    }

    /// <summary>Reads the scale factor of every allocated subband and turns it into the gain of the subband.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="channels">The channels in the frame.</param>
    /// <param name="state">Holds the allocation and receives the gains.</param>
    private static void ReadGains(ref MostSignificantBitReader reader, int channels, Mp2FrameState state)
    {
        var scalefactors = Mp2Tables.Scalefactors.Span;
        var scales = Mp2Tables.LevelScales.Span;
        for (var subband = 0; subband < Mp2Tables.Subbands; subband++)
        {
            for (var channel = 0; channel < channels; channel++)
            {
                var index = (channel * Mp2Tables.Subbands) + subband;
                var allocation = state.Allocation[index];
                if (allocation == 0)
                {
                    continue;
                }

                var scalefactor = (int)reader.Read(Mp2Tables.ScalefactorBits);
                state.Gains[index] = scales[ClassOf(allocation)] * scalefactors[scalefactor];
            }
        }
    }

    /// <summary>Reads the samples of one time step.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="channels">The channels in the frame.</param>
    /// <param name="state">Holds the allocation and gains and receives the samples.</param>
    /// <param name="step">The time step.</param>
    private static void ReadStep(ref MostSignificantBitReader reader, int channels, Mp2FrameState state, int step)
    {
        for (var subband = 0; subband < state.Bound; subband++)
        {
            for (var channel = 0; channel < channels; channel++)
            {
                ReadSample(ref reader, state, step, subband, channel, 1);
            }
        }

        for (var subband = state.Bound; subband < Mp2Tables.Subbands; subband++)
        {
            ReadSample(ref reader, state, step, subband, 0, channels);
        }
    }

    /// <summary>Reads one coded sample and stores it for one channel or for all the channels that share it.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="state">Holds the allocation and gains and receives the samples.</param>
    /// <param name="step">The time step.</param>
    /// <param name="subband">The subband.</param>
    /// <param name="firstChannel">The first channel the sample is for.</param>
    /// <param name="channelCount">The channels the sample is for.</param>
    private static void ReadSample(ref MostSignificantBitReader reader, Mp2FrameState state, int step, int subband, int firstChannel, int channelCount)
    {
        var allocation = state.Allocation[(firstChannel * Mp2Tables.Subbands) + subband];
        if (allocation == 0)
        {
            return;
        }

        var code = (int)reader.Read(allocation + 1);
        var half = Mp2Tables.ClassSteps[ClassOf(allocation)] >> 1;
        for (var channel = firstChannel; channel < firstChannel + channelCount; channel++)
        {
            state.Samples[(channel * Mp2Tables.ChannelSamples) + (step * Mp2Tables.Subbands) + subband] =
                (code - half) * state.Gains[(channel * Mp2Tables.Subbands) + subband];
        }
    }

    /// <summary>Gets the quantization class of an allocation code: the code gives one fewer bits than the sample has.</summary>
    /// <param name="allocation">The allocation code, 1 to 14.</param>
    /// <returns>The class.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ClassOf(int allocation) => Mp2Tables.Layer1Classes[allocation + 1];
}
