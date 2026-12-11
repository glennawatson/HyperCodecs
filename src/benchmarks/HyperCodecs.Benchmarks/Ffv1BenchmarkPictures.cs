// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Images;
using HyperCodecs.Video.Ffv1;

namespace HyperCodecs.Benchmarks;

/// <summary>Prepares and decodes the single keyframes used by FFV1 benchmarks.</summary>
internal static class Ffv1BenchmarkPictures
{
    /// <summary>Loads the generated keyframe into the reusable packet and opens its decoder.</summary>
    /// <param name="configuration">The encoder's configuration record.</param>
    /// <param name="size">The encoded dimensions.</param>
    /// <param name="encoded">The complete encoded keyframe.</param>
    /// <param name="packet">The caller-owned packet.</param>
    /// <returns>The decoder for the generated keyframe.</returns>
    /// <exception cref="InvalidDataException">The generated configuration did not open.</exception>
    internal static Ffv1Decoder PrepareGenerated(ReadOnlyMemory<byte> configuration, ImageSize size, ReadOnlySpan<byte> encoded, MediaPacket packet)
    {
        var track = new MediaTrack(0, MediaTrackKind.Video, MediaCodec.Ffv1, 0, 0, 0, size.Width, size.Height, configuration);
        encoded.CopyTo(packet.Begin(0, encoded.Length, 0, 0, true));
        return Ffv1Decoder.Create(track) ?? throw new InvalidDataException("The generated FFV1 configuration did not open.");
    }

    /// <summary>Gets the first keyframe and its track from an external benchmark fixture.</summary>
    /// <param name="path">The external container path.</param>
    /// <param name="packet">Receives the keyframe.</param>
    /// <param name="cancellationToken">Cancels reading the fixture.</param>
    /// <returns>The track the packet belongs to.</returns>
    /// <exception cref="InvalidDataException">The fixture did not open or start with a keyframe.</exception>
    internal static MediaTrack ReadExternalKeyframe(string path, MediaPacket packet, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var container = MediaContainers.Open(path) ?? throw new InvalidDataException("The external FFV1 file did not open.");
        if (!container.ReadPacket(packet) || !packet.IsKey)
        {
            throw new InvalidDataException("The external FFV1 file did not begin with a keyframe.");
        }

        return container.Tracks[packet.Track];
    }

    /// <summary>Decodes a keyframe and recycles its storage for the next invocation.</summary>
    /// <param name="decoder">The warmed decoder.</param>
    /// <param name="packet">The prepared keyframe.</param>
    /// <param name="frames">The reusable output list.</param>
    /// <param name="wide">Whether to count the 16-bit luma plane.</param>
    /// <returns>The luma sample count.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int DecodeLumaSize(Ffv1Decoder decoder, MediaPacket packet, List<VideoFrame> frames, bool wide)
    {
        decoder.Decode(packet, frames);
        var frame = frames[0];
        frames.Clear();
        decoder.Recycle(frame);
        return wide ? frame.Y16.Length : frame.Y.Length;
    }
}
