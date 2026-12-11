// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>
/// Checks MP3 reading and decoding against FFmpeg's decode of the same files, kept next to each file as 16 bit FLAC. A 16 bit reference
/// differs from the exact value by up to half a step, so the sound has to agree to a little over that.
/// </summary>
public sealed class Mp3Tests
{
    /// <summary>The largest difference allowed between a decoded sample and the reference: two steps of 16 bit sound.</summary>
    private const float Tolerance = 2F / 32_768F;

    /// <summary>The seed of the random bytes, so a failure can be repeated.</summary>
    private const int Seed = 20_261_026;

    /// <summary>The bytes of random data the not-an-MP3 test uses.</summary>
    private const int RandomLength = 70_000;

    /// <summary>The seconds into the file the seek test goes to.</summary>
    private const double SeekSeconds = 0.25;

    /// <summary>The samples at the end of the sound the seek test compares.</summary>
    private const int TailSamples = 4_000;

    /// <summary>Checks that the decoded sound agrees with the reference to within the tolerance.</summary>
    /// <param name="name">The file name without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("stereo-44100-128k")]
    [Arguments("joint-44100-128k")]
    [Arguments("stereo-48000-192k-lr")]
    [Arguments("vbr-44100")]
    [Arguments("stereo-32000-96k")]
    [Arguments("mono-22050-64k")]
    [Arguments("mono-8000-16k")]
    public async Task DecodedSound_AgreesWithTheReference(string name)
    {
        var decoded = AudioTestFiles.Decode($"{name}.mp3", CancellationToken.None);
        var reference = AudioTestFiles.Decode($"{name}.reference.flac", CancellationToken.None);

        await Assert.That(decoded.Count).IsEqualTo(reference.Count);
        await Assert.That(AudioTestFiles.LargestDifference(decoded.Samples, reference.Samples)).IsLessThanOrEqualTo(Tolerance);
    }

    /// <summary>Checks the duration the container reports against the sound the file holds.</summary>
    /// <param name="name">The file name without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("stereo-44100-128k")]
    [Arguments("vbr-44100")]
    [Arguments("mono-8000-16k")]
    public async Task Duration_MatchesTheDecodedLength(string name)
    {
        using var container = AudioTestFiles.Open($"{name}.mp3");
        var track = container.Tracks[0];
        var decoded = AudioTestFiles.Decode($"{name}.mp3", CancellationToken.None);

        var seconds = (double)decoded.Count / track.Channels / track.SampleRate;
        await Assert.That(container.Duration.TotalSeconds).IsEqualTo(seconds).Within(1D / track.SampleRate);
    }

    /// <summary>Checks that decoding from a seek reaches the same sound as decoding straight through.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Seek_ReachesTheSameSound()
    {
        const string name = "stereo-44100-128k.mp3";
        var whole = AudioTestFiles.Decode(name, CancellationToken.None);

        using var container = AudioTestFiles.Open(name);
        using var decoder = Required.Value(AudioDecoders.Create(container.Tracks[0]));
        await Assert.That(container.Seek(TimeSpan.FromSeconds(SeekSeconds))).IsTrue();
        var pcm = new PcmBuffer();
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            decoder.Decode(packet, pcm);
        }

        var tail = TailSamples * container.Tracks[0].Channels;
        await Assert.That(pcm.Samples[^tail..].SequenceEqual(whole.Samples[^tail..])).IsTrue();
    }

    /// <summary>Checks that bytes that are not an MP3 file are not opened as one.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NotMp3_IsNotOpened()
    {
        await using var stream = new MemoryStream(RandomData.Bytes(Seed, RandomLength));
        await Assert.That(MediaContainers.Open(stream)).IsNull();
    }
}
