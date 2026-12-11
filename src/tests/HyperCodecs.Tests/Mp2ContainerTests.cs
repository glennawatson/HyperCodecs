// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>
/// Checks that layer 1 and 2 sound is found and decoded in the containers that carry it. FFmpeg copied the frames of the elementary
/// files into each container, so the sound must equal FFmpeg's decode of the elementary file.
/// </summary>
public sealed class Mp2ContainerTests
{
    /// <summary>The sample rate of the files.</summary>
    private const int SampleRate = 44_100;

    /// <summary>The channels of the files.</summary>
    private const int StereoChannels = 2;

    /// <summary>Checks the track and the decoded sound of a layer 1 or 2 file in each container.</summary>
    /// <param name="file">The container file.</param>
    /// <param name="reference">The name of the reference the elementary file's decode is kept in.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("mp2-stereo-44100-128k.mp2", "mp2-stereo-44100-128k")]
    [Arguments("mp1-stereo-44100-384k.mp1", "mp1-stereo-44100-384k")]
    [Arguments("ts-mp2-stereo.ts", "mp2-stereo-44100-128k")]
    [Arguments("avi-mp2-stereo.avi", "mp2-stereo-44100-128k")]
    [Arguments("mkv-mp2-stereo.mkv", "mp2-stereo-44100-128k")]
    [Arguments("mkv-mp1-stereo.mkv", "mp1-stereo-44100-384k")]
    [Arguments("mp4-mp2-stereo.mp4", "mp2-stereo-44100-128k")]
    public async Task Container_HoldsAnMp2TrackThatDecodes(string file, string reference)
    {
        using var container = AudioTestFiles.Open(file);
        var expected = AudioTestFiles.Decode($"{reference}.reference.flac", CancellationToken.None);

        await Assert.That(container.Tracks[0].Codec).IsEqualTo(MediaCodec.Mp2);
        await Assert.That(container.Tracks[0].SampleRate).IsEqualTo(SampleRate);
        await Assert.That(container.Tracks[0].Channels).IsEqualTo(StereoChannels);
        var decoded = AudioTestFiles.Decode(container, CancellationToken.None);

        await Assert.That(decoded.Count).IsEqualTo(expected.Count);
        await Assert.That(AudioTestFiles.LargestDifference(decoded.Samples, expected.Samples)).IsLessThanOrEqualTo(AudioTestFiles.Tolerance);
    }
}
