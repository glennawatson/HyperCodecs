// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>
/// Checks Ogg Vorbis reading and decoding against FFmpeg's decode of the same files, kept next to each file as 16 bit FLAC. FFmpeg
/// ends the sound a block earlier or later than the stream's last granule position says, so the sound is compared up to the shorter
/// of the two and the length is checked against the stream's own end.
/// </summary>
public sealed class VorbisTests
{
    /// <summary>The largest difference allowed between a decoded sample and the reference: two steps of 16 bit sound.</summary>
    private const float Tolerance = 2F / 32_768F;

    /// <summary>The seconds into the file the seek test goes to.</summary>
    private const double SeekSeconds = 0.25;

    /// <summary>The samples at the end of the sound the seek test compares.</summary>
    private const int TailSamples = 2_000;

    /// <summary>The most FFmpeg's length may differ from the stream's, in samples.</summary>
    private const int LengthSlack = 512;

    /// <summary>The most channels a test file has, which scales the slack in a count of interleaved samples.</summary>
    private const int StereoChannels = 2;

    /// <summary>The seed of the random bytes, so a failure can be repeated.</summary>
    private const int Seed = 20_261_027;

    /// <summary>The bytes of random data the not-an-Ogg-file test uses.</summary>
    private const int RandomLength = 5_000;

    /// <summary>Checks that the decoded sound agrees with the reference to within the tolerance.</summary>
    /// <param name="name">The file name without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("vorbis-stereo-44100")]
    [Arguments("vorbis-mono-22050")]
    [Arguments("vorbis-stereo-48000-low")]
    public async Task DecodedSound_AgreesWithTheReference(string name)
    {
        var decoded = AudioTestFiles.Decode($"{name}.ogg", CancellationToken.None);
        var reference = AudioTestFiles.Decode($"{name}.reference.flac", CancellationToken.None);

        await Assert.That(Math.Abs(decoded.Count - reference.Count)).IsLessThanOrEqualTo(LengthSlack * StereoChannels);
        await Assert.That(AudioTestFiles.LargestDifference(decoded.Samples, reference.Samples)).IsLessThanOrEqualTo(Tolerance);
    }

    /// <summary>Checks that the decoded sound of files with three to eight channels agrees with the reference, so every channel layout puts each channel in its place.</summary>
    /// <param name="name">The file name without its extension.</param>
    /// <param name="channels">The channels.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("vorbis-3ch", 3)]
    [Arguments("vorbis-quad", 4)]
    [Arguments("vorbis-5ch", 5)]
    [Arguments("vorbis-6ch", 6)]
    [Arguments("vorbis-7ch", 7)]
    [Arguments("vorbis-8ch", 8)]
    public async Task DecodedMultichannelSound_AgreesWithTheReference(string name, int channels)
    {
        var decoded = AudioTestFiles.Decode($"{name}.ogg", CancellationToken.None);
        var reference = AudioTestFiles.Decode($"{name}.reference.flac", CancellationToken.None);

        await Assert.That(Math.Abs(decoded.Count - reference.Count)).IsLessThanOrEqualTo(LengthSlack * channels);
        await Assert.That(AudioTestFiles.LargestDifference(decoded.Samples, reference.Samples)).IsLessThanOrEqualTo(Tolerance);
    }

    /// <summary>Checks that the sound is as long as the container says.</summary>
    /// <param name="name">The file name without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("vorbis-stereo-44100")]
    [Arguments("vorbis-mono-22050")]
    public async Task Length_MatchesTheDuration(string name)
    {
        using var container = AudioTestFiles.Open($"{name}.ogg");
        var track = container.Tracks[0];
        var decoded = AudioTestFiles.Decode($"{name}.ogg", CancellationToken.None);

        var seconds = (double)decoded.Count / track.Channels / track.SampleRate;
        await Assert.That(container.Duration.TotalSeconds).IsEqualTo(seconds).Within(1D / track.SampleRate);
    }

    /// <summary>Checks that decoding from a seek reaches the same sound as decoding straight through.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Seek_ReachesTheSameSound()
    {
        const string name = "vorbis-stereo-44100.ogg";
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

    /// <summary>Checks that bytes that are not an Ogg file are not opened as one.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NotOgg_IsNotOpened()
    {
        await using var stream = new MemoryStream(RandomData.Bytes(Seed, RandomLength));
        await Assert.That(MediaContainers.Open(stream)).IsNull();
    }
}
