// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;

namespace HyperCodecs.Tests;

/// <summary>Checks that damaged MPEG video packets fail cleanly or produce pictures with complete planes.</summary>
internal static class MpegVideoFuzzChecks
{
    /// <summary>Truncates and changes one picture per generated case, preserving the rest of the clip.</summary>
    /// <param name="name">The fixture file name.</param>
    /// <param name="seed">The repeatable generator seed.</param>
    /// <param name="cases">The number of mutations.</param>
    /// <returns>The number of pictures in the original clip.</returns>
    internal static int SampleDamagedPictures(string name, string seed, int cases)
    {
        var clip = MpegVideoTestPackets.Read(name, out var track);
        Gen.Select(
                Gen.Int[0, clip.Count - 1],
                Gen.Int[0, int.MaxValue],
                Gen.Int[0, int.MaxValue],
                static (picture, length, bit) => new MpegVideoPacketMutation(picture, length, bit))
            .Sample(mutation => CheckClip(track, clip, mutation), seed: seed, iter: cases, threads: 1);
        return clip.Count;
    }

    /// <summary>Decodes one packet in a fresh decoder when the track is accepted.</summary>
    /// <param name="track">The track configuration.</param>
    /// <param name="data">The packet data.</param>
    /// <returns>The outcome of creating the decoder and processing the packet.</returns>
    internal static MpegVideoFuzzOutcome Decode(MediaTrack track, byte[] data)
    {
        VideoDecoder? decoder = null;
        try
        {
            decoder = VideoDecoders.Create(track);
            return decoder is null ? MpegVideoFuzzOutcome.Rejected : DecodePacket(decoder, data);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            return MpegVideoFuzzOutcome.Rejected;
        }
        finally
        {
            decoder?.Dispose();
        }
    }

    /// <summary>Decodes a packet and checks the returned picture planes.</summary>
    /// <param name="decoder">The current decoder and its references.</param>
    /// <param name="data">The packet bytes.</param>
    /// <returns>The decode outcome.</returns>
    internal static MpegVideoFuzzOutcome DecodePacket(VideoDecoder decoder, byte[] data)
    {
        var packet = new MediaPacket();
        data.CopyTo(packet.Begin(0, data.Length, 0, 0, true));
        List<VideoFrame> frames = [];
        try
        {
            decoder.Decode(packet, frames);
            return frames.TrueForAll(static frame => frame.Y.Length == frame.Width * frame.Height && frame.U.Length == frame.ChromaWidth * frame.ChromaHeight)
                ? MpegVideoFuzzOutcome.Whole
                : MpegVideoFuzzOutcome.Broken;
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            return frames.Count == 0 ? MpegVideoFuzzOutcome.Rejected : MpegVideoFuzzOutcome.Broken;
        }
    }

    /// <summary>Checks each packet of the clip with one picture replaced.</summary>
    /// <param name="track">The video track.</param>
    /// <param name="clip">The original pictures.</param>
    /// <param name="mutation">The picture to replace and its changes.</param>
    /// <returns>Whether no packet broke the decoder's contract.</returns>
    private static bool CheckClip(MediaTrack track, List<byte[]> clip, MpegVideoPacketMutation mutation)
    {
        using var decoder = Required.Value(VideoDecoders.Create(track));
        for (var index = 0; index < clip.Count; index++)
        {
            var picture = clip[index];
            var data = index == mutation.Picture ? FixtureByteCopies.TruncateAndFlip(picture, mutation.Length, mutation.Bit) : picture;
            if (DecodePacket(decoder, data) == MpegVideoFuzzOutcome.Broken)
            {
                return false;
            }
        }

        return true;
    }
}
