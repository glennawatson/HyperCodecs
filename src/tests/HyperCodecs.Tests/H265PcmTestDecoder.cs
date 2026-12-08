// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.H265;

namespace HyperCodecs.Tests;

/// <summary>Packages an Annex B test picture for the length-prefixed video decoder entry point.</summary>
internal static class H265PcmTestDecoder
{
    /// <summary>The offset of the length-size field in the decoder configuration record.</summary>
    private const int LengthSizeAt = 21;

    /// <summary>The offset of the array count.</summary>
    private const int ArrayCountAt = 22;

    /// <summary>The offset of the first parameter-set array.</summary>
    private const int ArraysAt = 23;

    /// <summary>The size of one array's type, count, and first NAL unit length fields.</summary>
    private const int ArrayHeader = 1 + sizeof(ushort) + sizeof(ushort);

    /// <summary>Decodes one Annex B test picture through the public software video decoder.</summary>
    /// <param name="encoded">The parameter sets and picture.</param>
    /// <param name="cancellationToken">Cancels before processing the picture.</param>
    /// <returns>The sole decoded frame.</returns>
    /// <exception cref="InvalidOperationException">If the decoder is unavailable or does not return exactly one frame.</exception>
    internal static VideoFrame Decode(ReadOnlySpan<byte> encoded, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        List<NalRange> units = [];
        NetworkAbstractionLayerUnits.ListByteStream(encoded, units);
        var sequenceParameterSet = units[1];
        var configuration = DecoderConfiguration(encoded.Slice(sequenceParameterSet.Offset, sequenceParameterSet.Length));
        MediaTrack track = new(0, MediaTrackKind.Video, MediaCodec.H265, 0, 0, 0, 0, 0, configuration);
        using var decoder = VideoDecoders.Create(track) ?? throw new InvalidOperationException("The HEVC decoder rejected the PCM sequence parameter set.");
        var packet = CreatePacket(encoded, units);
        List<VideoFrame> frames = [];
        cancellationToken.ThrowIfCancellationRequested();
        decoder.Decode(packet, frames);
        decoder.Flush(frames);
        return frames.Single();
    }

    /// <summary>Builds the configuration input that provides an SPS and four-byte lengths to the decoder.</summary>
    /// <param name="sequenceParameterSet">The escaped SPS including its NAL header.</param>
    /// <returns>A decoder configuration with one SPS array.</returns>
    private static byte[] DecoderConfiguration(ReadOnlySpan<byte> sequenceParameterSet)
    {
        var configuration = new byte[ArraysAt + ArrayHeader + sequenceParameterSet.Length];
        configuration[0] = 1;
        configuration[LengthSizeAt] = sizeof(uint) - 1;
        configuration[ArrayCountAt] = 1;
        configuration[ArraysAt] = H265NetworkAbstractionLayer.SequenceParameterSet;
        BinaryPrimitives.WriteUInt16BigEndian(configuration.AsSpan(ArraysAt + 1), 1);
        BinaryPrimitives.WriteUInt16BigEndian(configuration.AsSpan(ArraysAt + 1 + sizeof(ushort)), (ushort)sequenceParameterSet.Length);
        sequenceParameterSet.CopyTo(configuration.AsSpan(ArraysAt + ArrayHeader));
        return configuration;
    }

    /// <summary>Replaces Annex B start codes with four-byte NAL lengths.</summary>
    /// <param name="encoded">The complete Annex B byte stream.</param>
    /// <param name="units">The ranges of NAL units without start codes.</param>
    /// <returns>The decoder's input packet.</returns>
    private static MediaPacket CreatePacket(ReadOnlySpan<byte> encoded, List<NalRange> units)
    {
        var packet = new MediaPacket();
        var bytes = packet.Begin(0, units.Sum(static unit => unit.Length + sizeof(uint)), 0, 0, isKey: true);
        foreach (var (offset, length) in units)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes, (uint)length);
            encoded.Slice(offset, length).CopyTo(bytes[sizeof(uint)..]);
            bytes = bytes[(sizeof(uint) + length)..];
        }

        return packet;
    }
}
