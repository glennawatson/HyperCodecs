// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Feeds the writer's native Annex B output to the managed packet decoder.</summary>
internal static class H264PulseCodeModulationTestDecode
{
    /// <summary>The all-ones byte that selects a four-byte length prefix in the decoder configuration.</summary>
    private const byte FourByteLengths = 0xFF;

    /// <summary>The reserved high bits and the count of one SPS in the decoder configuration.</summary>
    private const byte OneSequence = 0xE1;

    /// <summary>The count of bytes needed to read profile, flags and level in the SPS.</summary>
    private const int ProfileLength = 3;

    /// <summary>The expected number of units ahead of the first coded slice.</summary>
    private const int ParameterSets = 2;

    /// <summary>Decodes and compares the visible planes of one Annex B picture.</summary>
    /// <param name="stream">The complete encoded stream.</param>
    /// <param name="expected">The picture supplied to the writer.</param>
    /// <param name="cancellationToken">Cancels the comparison before decoding.</param>
    /// <returns>Whether the number of frames, dimensions and samples match.</returns>
    internal static bool Matches(ReadOnlySpan<byte> stream, VideoFrame expected, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var ranges = new List<NalRange>();
        NetworkAbstractionLayerUnits.ListByteStream(stream, ranges);
        if (ranges.Count <= ParameterSets)
        {
            return false;
        }

        var sequenceParameterSet = stream.Slice(ranges[0].Offset, ranges[0].Length);
        var pictureParameterSet = stream.Slice(ranges[1].Offset, ranges[1].Length);
        var configuration = MakeConfiguration(sequenceParameterSet, pictureParameterSet);
        var track = new MediaTrack(0, MediaTrackKind.Video, MediaCodec.H264, 0, 0, 0, expected.Width, expected.Height, configuration.WrittenMemory);
        using var decoder = H264Decoder.Create(track);
        var output = new List<VideoFrame>();
        decoder.Decode(MakePacket(stream, ranges), output);
        decoder.Flush(output);
        return output.Count == 1 && SamePlanes(expected, output[0]);
    }

    /// <summary>Builds the two-set configuration understood by the packet decoder.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set including its NAL header.</param>
    /// <param name="pictureParameterSet">The picture parameter set including its NAL header.</param>
    /// <returns>The bytes of the decoder configuration record.</returns>
    private static ArrayBufferWriter<byte> MakeConfiguration(ReadOnlySpan<byte> sequenceParameterSet, ReadOnlySpan<byte> pictureParameterSet)
    {
        var configuration = new ArrayBufferWriter<byte>();
        configuration.Write([(byte)1]);
        configuration.Write(sequenceParameterSet.Slice(1, ProfileLength));
        configuration.Write([FourByteLengths, OneSequence]);
        WriteSet(configuration, sequenceParameterSet);
        configuration.Write([(byte)1]);
        WriteSet(configuration, pictureParameterSet);
        return configuration;
    }

    /// <summary>Appends a length-prefixed parameter set to the decoder configuration.</summary>
    /// <param name="configuration">The decoder configuration being written.</param>
    /// <param name="set">The parameter set.</param>
    private static void WriteSet(ArrayBufferWriter<byte> configuration, ReadOnlySpan<byte> set)
    {
        BinaryPrimitives.WriteUInt16BigEndian(configuration.GetSpan(sizeof(ushort)), (ushort)set.Length);
        configuration.Advance(sizeof(ushort));
        configuration.Write(set);
    }

    /// <summary>Builds the decoder's packet containing all slices of the same picture.</summary>
    /// <param name="stream">The Annex B stream.</param>
    /// <param name="ranges">The ranges of its NAL units.</param>
    /// <returns>The packet with four-byte lengths instead of start codes.</returns>
    private static MediaPacket MakePacket(ReadOnlySpan<byte> stream, List<NalRange> ranges)
    {
        var data = new ArrayBufferWriter<byte>();
        for (var index = ParameterSets; index < ranges.Count; index++)
        {
            var range = ranges[index];
            BinaryPrimitives.WriteInt32BigEndian(data.GetSpan(sizeof(int)), range.Length);
            data.Advance(sizeof(int));
            data.Write(stream.Slice(range.Offset, range.Length));
        }

        var packet = new MediaPacket();
        data.WrittenSpan.CopyTo(packet.Begin(0, data.WrittenCount, 0, 0, isKey: true));
        return packet;
    }

    /// <summary>Compares the visible dimensions and all planar samples.</summary>
    /// <param name="expected">The input picture.</param>
    /// <param name="actual">The decoded picture.</param>
    /// <returns>Whether the decoder returned the original sample values and dimensions.</returns>
    private static bool SamePlanes(VideoFrame expected, VideoFrame actual) => expected.Width == actual.Width
        && expected.Height == actual.Height && expected.Y.AsSpan().SequenceEqual(actual.Y)
        && expected.U.AsSpan().SequenceEqual(actual.U) && expected.V.AsSpan().SequenceEqual(actual.V);
}
