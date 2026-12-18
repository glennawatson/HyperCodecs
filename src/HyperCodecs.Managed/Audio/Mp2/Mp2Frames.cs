// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Mp3;

namespace HyperCodecs.Mp2;

/// <summary>Reads a whole layer 1 or 2 frame into subband samples.</summary>
internal static class Mp2Frames
{
    /// <summary>Reads a frame and checks its protection when it has any.</summary>
    /// <param name="header">The frame header.</param>
    /// <param name="frame">The whole frame, from its header to its last byte.</param>
    /// <param name="state">Receives the subband samples.</param>
    /// <returns><see langword="false"/> when the frame's check does not match, which means the frame is damaged and its samples were not read.</returns>
    /// <exception cref="InvalidDataException">The frame is too short for what it codes, or codes a value that is not allowed.</exception>
    internal static bool Read(in Mp3FrameHeader header, ReadOnlySpan<byte> frame, Mp2FrameState state)
    {
        var bodyStart = Mp3FrameHeader.Length + (header.HasCyclicRedundancyCheck ? Mp3FrameHeader.CyclicRedundancyCheckLength : 0);
        if (frame.Length < bodyStart)
        {
            throw new InvalidDataException("The MPEG audio frame is shorter than its header.");
        }

        var steps = header.SamplesPerFrame / Mp2Tables.Subbands;
        for (var channel = 0; channel < header.Channels; channel++)
        {
            state.Samples.AsSpan(channel * Mp2Tables.ChannelSamples, steps * Mp2Tables.Subbands).Clear();
        }

        var reader = new MostSignificantBitReader(frame[bodyStart..]);
        var isLayer1 = header.Layer == Mp3FrameHeader.Layer1;
        if (isLayer1)
        {
            Mp2Layer1.ReadAllocation(ref reader, header, state);
        }
        else
        {
            Mp2Layer2.ReadAllocation(ref reader, header, Mp2Tables.Kilobits(header, frame.Length), state);
        }

        ThrowIfOverrun(reader.IsOverrun);
        if (header.HasCyclicRedundancyCheck && !Mp2CyclicRedundancyCheck.Matches(frame, reader.BitPosition))
        {
            return false;
        }

        if (isLayer1)
        {
            Mp2Layer1.ReadSamples(ref reader, header, state);
        }
        else
        {
            Mp2Layer2.ReadSamples(ref reader, header, state);
        }

        ThrowIfOverrun(reader.IsOverrun);
        return true;
    }

    /// <summary>Throws when more bits were read than the frame holds.</summary>
    /// <param name="isOverrun">Whether the reader went past the end of the frame.</param>
    /// <exception cref="InvalidDataException">The frame ended early.</exception>
    private static void ThrowIfOverrun(bool isOverrun)
    {
        if (isOverrun)
        {
            throw new InvalidDataException("The MPEG audio frame ends before its data does.");
        }
    }
}
