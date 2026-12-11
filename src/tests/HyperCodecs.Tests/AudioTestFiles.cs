// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace HyperCodecs.Tests;

/// <summary>Opens, decodes and compares audio fixtures and their independent references.</summary>
internal static class AudioTestFiles
{
    /// <summary>The largest difference allowed between a decoded sample and the reference: two steps of 16 bit sound.</summary>
    internal const float Tolerance = 2F / 32_768F;

    /// <summary>The steps of 16 bit sound.</summary>
    private const float SixteenBitSteps = 32_768F;

    /// <summary>The largest value a 16 bit sample holds, as a fraction of full scale.</summary>
    private const float LargestSixteenBit = 32_767F / SixteenBitSteps;

    /// <summary>Gets the path of a test file.</summary>
    /// <param name="name">The file name.</param>
    /// <returns>The full path.</returns>
    internal static string PathOf(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    /// <summary>Opens a test file.</summary>
    /// <param name="name">The file name.</param>
    /// <returns>The container.</returns>
    /// <exception cref="InvalidDataException">The file did not open.</exception>
    internal static MediaContainer Open(string name) =>
        MediaContainers.Open(PathOf(name)) ?? throw new InvalidDataException($"{name} did not open.");

    /// <summary>Decodes a whole file.</summary>
    /// <param name="name">The file name.</param>
    /// <param name="cancellationToken">Cancels between packets.</param>
    /// <returns>All the sound.</returns>
    internal static PcmBuffer Decode(string name, CancellationToken cancellationToken)
    {
        using var container = Open(name);
        return Decode(container, cancellationToken);
    }

    /// <summary>Decodes everything left in a container.</summary>
    /// <param name="container">The container.</param>
    /// <param name="cancellationToken">Cancels between packets.</param>
    /// <returns>All the sound.</returns>
    internal static PcmBuffer Decode(MediaContainer container, CancellationToken cancellationToken) =>
        DecodePackets(container, 0, filterTrack: false, cancellationToken);

    /// <summary>Decodes only the audio packets of a mixed container.</summary>
    /// <param name="name">The file name.</param>
    /// <param name="cancellationToken">Cancels between packets.</param>
    /// <returns>The first audio track's samples.</returns>
    internal static PcmBuffer DecodeAudioTrack(string name, CancellationToken cancellationToken)
    {
        using var container = Open(name);
        return DecodeTrack(container, container.FindTrack(MediaTrackKind.Audio), cancellationToken);
    }

    /// <summary>Decodes only packets from a selected audio track.</summary>
    /// <param name="container">The open fixture.</param>
    /// <param name="index">The track index.</param>
    /// <param name="cancellationToken">Cancels between packets.</param>
    /// <returns>The track's decoded samples.</returns>
    internal static PcmBuffer DecodeTrack(MediaContainer container, int index, CancellationToken cancellationToken) =>
        DecodePackets(container, index, filterTrack: true, cancellationToken);

    /// <summary>Finds the largest difference between a decoded sound and a 16 bit reference of the same length.</summary>
    /// <param name="decoded">The decoded sound.</param>
    /// <param name="reference">The reference.</param>
    /// <returns>The largest difference once the decoded sound is cut to what 16 bits hold.</returns>
    internal static float LargestDifference(ReadOnlySpan<float> decoded, ReadOnlySpan<float> reference)
    {
        var largest = 0F;
        for (var index = 0; index < decoded.Length && index < reference.Length; index++)
        {
            var clipped = Math.Clamp(decoded[index], -1F, LargestSixteenBit);
            largest = Math.Max(largest, Math.Abs(clipped - reference[index]));
        }

        return largest;
    }

    /// <summary>Hashes sound as 16 bit little endian samples, the form FFmpeg's raw output has.</summary>
    /// <param name="samples">The sound.</param>
    /// <returns>The SHA-256 as lower case hex.</returns>
    internal static string HashAsSixteenBit(ReadOnlySpan<float> samples)
    {
        var bytes = new byte[samples.Length * sizeof(short)];
        for (var index = 0; index < samples.Length; index++)
        {
            var value = (short)Math.Clamp((int)MathF.Round(samples[index] * SixteenBitSteps), short.MinValue, short.MaxValue);
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(index * sizeof(short)), value);
        }

        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>Feeds container packets to the decoder of the selected track.</summary>
    /// <param name="container">The open fixture at its current position.</param>
    /// <param name="index">The track that supplies the decoder configuration.</param>
    /// <param name="filterTrack">Whether the fixture also contains packets from other tracks.</param>
    /// <param name="cancellationToken">Cancels between packets.</param>
    /// <returns>The decoded samples.</returns>
    private static PcmBuffer DecodePackets(MediaContainer container, int index, bool filterTrack, CancellationToken cancellationToken)
    {
        using var decoder = Required.Value(AudioDecoders.Create(container.Tracks[index]));
        var packet = new MediaPacket();
        var pcm = new PcmBuffer();
        while (container.ReadPacket(packet))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!filterTrack || packet.Track == index)
            {
                decoder.Decode(packet, pcm);
            }
        }

        return pcm;
    }
}
