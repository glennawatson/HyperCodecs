// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using HyperCodecs.Containers.MpegTs;

namespace HyperCodecs.Containers.MpegProgram;

/// <summary>Makes the packets of a 16-bit linear PCM stream of private stream 1, one for each packetized elementary stream packet, without the DVD-Video header.</summary>
internal static class MpegProgramLinearPcmTrack
{
    /// <summary>The bits in a sample of the one quantization this library reads: 20 and 24 bit samples are packed in groups the decoders do not read.</summary>
    private const int SampleBits = 16;

    /// <summary>The bytes in a 16-bit sample.</summary>
    private const int SampleBytes = SampleBits / BitsPerByte;

    /// <summary>The bits in a byte.</summary>
    private const int BitsPerByte = 8;

    /// <summary>Builds the track and adds its packets.</summary>
    /// <param name="input">The stream.</param>
    /// <param name="packets">Receives the packets, with times in seconds of the 90 kHz clock.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The track, or <see langword="null"/> when no packet has a valid 16-bit header.</returns>
    internal static MediaTrack? Build(in MpegTsTrackInput input, ref ContainerPacketBuffer<MpegTsPacket> packets, CancellationToken cancellationToken)
    {
        var units = input.Data.Units.Items;
        MediaTrack? track = null;
        var format = default(MpegProgramLinearPcmFormat);
        var ticks = 0L;
        var clocked = false;
        var time = 0.0;
        for (var index = 0; index < units.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var unit = units[index];
            var length = (int)Math.Min(EndOf(units, index, input.Data.Length) - unit.StreamOffset, int.MaxValue);
            if (!TryHeader(input.Elementary, unit.StreamOffset, track is null, format, out var unitFormat))
            {
                continue;
            }

            format = unitFormat;
            track ??= new(input.Track, MediaTrackKind.Audio, MediaCodec.Pcm, format.SampleRate, format.Channels, SampleBits, 0, 0, default);

            // A packet holds whole samples of every channel; the bytes of one cut short are dropped.
            var blockBytes = format.Channels * SampleBytes;
            var payload = (length - MpegProgramLinearPcmFormat.HeaderLength) / blockBytes * blockBytes;
            if (payload <= 0)
            {
                continue;
            }

            if (unit.PresentationTimestamp is { } stamp)
            {
                ticks = clocked ? MpegProgramVideoClock.Unwrap(stamp, ticks) : stamp;
                clocked = true;
                time = (double)ticks / MpegPacketizedElementaryStreamPayloadHeaders.ClockFrequency;
            }

            var duration = (double)payload / blockBytes / format.SampleRate;
            packets.Add(new(unit.StreamOffset + MpegProgramLinearPcmFormat.HeaderLength, 0, payload, input.Track, time, duration, true));
            time += duration;
        }

        return track;
    }

    /// <summary>Turns 16-bit samples written big-endian to little-endian, in place.</summary>
    /// <param name="samples">The samples; a last odd byte is left as it is.</param>
    internal static void SwapToLittleEndian(Span<byte> samples)
    {
        var words = MemoryMarshal.Cast<byte, ushort>(samples);
        BinaryPrimitives.ReverseEndianness(words, words);
    }

    /// <summary>Gets the stream offset where a packetized elementary stream packet's payload ends.</summary>
    /// <param name="units">The packetized elementary stream packet starts.</param>
    /// <param name="index">The index of the packet.</param>
    /// <param name="streamLength">The stream's length.</param>
    /// <returns>The offset of the next packet's start, or the stream's end.</returns>
    private static long EndOf(ReadOnlySpan<MpegTsUnit> units, int index, long streamLength) => index + 1 < units.Length ? units[index + 1].StreamOffset : streamLength;

    /// <summary>Reads and checks the header of a packet.</summary>
    /// <param name="elementary">The joined stream.</param>
    /// <param name="offset">The stream offset of the packet's header.</param>
    /// <param name="isFirst">Whether this is the track's first packet, which sets the format.</param>
    /// <param name="format">The track's format, once it has one.</param>
    /// <param name="unitFormat">Receives the packet's format.</param>
    /// <returns>Whether the header is valid, holds 16-bit samples and, after the first packet, matches the track's format.</returns>
    private static bool TryHeader(FileWindow elementary, long offset, bool isFirst, in MpegProgramLinearPcmFormat format, out MpegProgramLinearPcmFormat unitFormat) =>
        MpegProgramLinearPcmFormat.TryRead(elementary.Get(offset, MpegProgramLinearPcmFormat.HeaderLength), out unitFormat)
        && unitFormat.BitsPerSample == SampleBits
        && (isFirst || unitFormat == format);
}
