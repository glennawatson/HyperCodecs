// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>
/// Checks Opus decoding against FFmpeg's decode of the same files, kept next to each file as 16 bit FLAC. The two decoders use different
/// arithmetic, so the sound has to agree closely rather than exactly: the error has to be far below the sound.
/// </summary>
public sealed class OpusDecodeTests
{
    /// <summary>The least ratio of sound to error, in decibels, a decode may have against the reference.</summary>
    private const double MinimumSignalToError = 90D;

    /// <summary>The samples a stereo decode may differ in length from the reference by.</summary>
    private const int StereoEndSlack = 2 * EndSlack;

    /// <summary>The least root mean square level a reference of the quiet files may have.</summary>
    private const double QuietLevel = 0.001D;

    /// <summary>The least root mean square level the reference may have, which shows it is sound and not silence.</summary>
    private const double MinimumLevel = 0.01D;

    /// <summary>The ratio of an amplitude to a decibel, for turning an energy ratio into decibels.</summary>
    private const double DecibelsPerDecade = 10D;

    /// <summary>The greatest root mean square error a decode may have against libopus, full scale being 1: ten steps of a 16 bit sample.</summary>
    private const double MaximumError = 10D / 32768D;

    /// <summary>The samples the decoded length may differ from the reference by: the end of the last frame past the end of the sound.</summary>
    private const int EndSlack = 2_880;

    /// <summary>Checks that a file decodes to the reference sound.</summary>
    /// <param name="name">The file name without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("opus-mono-voip")]
    [Arguments("silk-mono-nb-20ms")]
    [Arguments("silk-mono-mb-10ms")]
    [Arguments("silk-mono-wb-20ms")]
    [Arguments("silk-mono-wb-60ms")]
    [Arguments("silk-stereo-wb-20ms")]
    [Arguments("hybrid-mono-10ms")]
    [Arguments("hybrid-stereo-20ms")]
    [Arguments("opus-stereo-lowdelay")]
    [Arguments("opus-stereo-music")]
    [Arguments("celt-stereo-2p5ms")]
    [Arguments("celt-stereo-5ms")]
    [Arguments("celt-stereo-10ms")]
    [Arguments("celt-stereo-20ms-lowrate")]
    [Arguments("celt-mono-10ms-narrow")]
    public async Task File_AgreesWithTheReference(string name)
    {
        var decoded = Decode($"{name}.opus");
        var reference = Decode($"{name}.reference.flac");

        await Assert.That(Math.Abs(decoded.Count - reference.Count)).IsLessThanOrEqualTo(EndSlack);
        await Assert.That(RootMeanSquare(reference.Samples)).IsGreaterThan(MinimumLevel);
        await Assert.That(SignalToError(decoded.Samples, reference.Samples)).IsGreaterThanOrEqualTo(MinimumSignalToError);
    }

    /// <summary>
    /// Checks that a file made with FEC, DTX, mode changes or an unusual bandwidth decodes to what libopus decodes, to within a few steps of a 16 bit sample.
    /// The files are quiet in places, so the error is held to an absolute level instead of a ratio.
    /// </summary>
    /// <param name="name">The file name without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("silk-fec-mono-40ms")]
    [Arguments("silk-fec-mono-60ms")]
    [Arguments("silk-fec-mono-nb-20ms")]
    [Arguments("silk-fec-mono-mb-20ms")]
    [Arguments("silk-fec-dual-20ms")]
    [Arguments("silk-stereo-switch-20ms")]
    [Arguments("silk-stereo-wide-40ms")]
    [Arguments("silk-stereo-wide-60ms")]
    [Arguments("dtx-mixed-mono")]
    [Arguments("auto-mixed-stereo-20ms")]
    [Arguments("auto-mixed-stereo-lowrate")]
    [Arguments("silk-mono-in-stereo")]
    [Arguments("hybrid-mono-in-stereo")]
    [Arguments("celt-mono-in-stereo")]
    [Arguments("celt-stereo-40ms")]
    [Arguments("celt-stereo-60ms-cbr")]
    [Arguments("celt-stereo-narrow")]
    [Arguments("celt-stereo-wide")]
    [Arguments("celt-stereo-superwide")]
    public async Task File_AgreesWithLibopus(string name)
    {
        var decoded = Decode($"{name}.opus");
        var reference = Decode($"{name}.reference.flac");

        await Assert.That(Math.Abs(decoded.Count - reference.Count)).IsLessThanOrEqualTo(StereoEndSlack);
        await Assert.That(RootMeanSquare(reference.Samples)).IsGreaterThan(QuietLevel);
        await Assert.That(RootMeanSquareError(decoded.Samples, reference.Samples)).IsLessThan(MaximumError);
    }

    /// <summary>
    /// Checks that loud sound, which clips, decodes to what libopus decodes to floats and FFmpeg then clips to 16 bits. libopus softens loud sound
    /// when it writes 16 bit sound itself, which this decoder does not do, so these references are made from its float output.
    /// </summary>
    /// <param name="name">The file name without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("loud-silk-mono")]
    [Arguments("loud-silk-stereo")]
    [Arguments("noise-silk-mono-60ms")]
    [Arguments("noise-silk-dual")]
    [Arguments("noise-celt-mono")]
    [Arguments("noise-celt-dual")]
    [Arguments("noise-celt-highrate")]
    [Arguments("noise-celt-5ms")]
    [Arguments("square-celt")]
    [Arguments("square-silk")]
    [Arguments("chirp-mono-10ms")]
    [Arguments("chirp-silk-mono")]
    [Arguments("chirp-celt-2p5ms")]
    [Arguments("loud-silk-highrate")]
    [Arguments("noise-silk-highrate")]
    [Arguments("noise-silk-nb-highrate")]
    [Arguments("silk-mono-mb-10ms-voiced")]
    [Arguments("silk-mono-nb-10ms-voiced")]
    [Arguments("silk-stereo-switch-10ms")]
    [Arguments("silk-stereo-wide-20ms")]
    public Task LoudFile_AgreesWithLibopusFloat(string name) => File_AgreesWithLibopus(name);

    /// <summary>Finds the root mean square of a sound.</summary>
    /// <param name="samples">The sound.</param>
    /// <returns>The level, with full scale being 1.</returns>
    private static double RootMeanSquare(ReadOnlySpan<float> samples)
    {
        double energy = 0;
        foreach (var sample in samples)
        {
            energy += sample * sample;
        }

        return Math.Sqrt(energy / samples.Length);
    }

    /// <summary>Finds the root mean square of the difference of two sounds over the samples both have.</summary>
    /// <param name="decoded">The decoded sound.</param>
    /// <param name="reference">The reference.</param>
    /// <returns>The level of the error, with full scale being 1.</returns>
    private static double RootMeanSquareError(ReadOnlySpan<float> decoded, ReadOnlySpan<float> reference)
    {
        var count = Math.Min(decoded.Length, reference.Length);
        double error = 0;
        for (var index = 0; index < count; index++)
        {
            // The reference is 16 bit, so loud sound is clipped in it and not in the decoder's floats.
            var difference = Math.Clamp(decoded[index], -1F, 1F) - reference[index];
            error += difference * difference;
        }

        return Math.Sqrt(error / count);
    }

    /// <summary>Gets the path of a test file.</summary>
    /// <param name="name">The file name.</param>
    /// <returns>The full path.</returns>
    private static string PathOf(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    /// <summary>Opens a test file.</summary>
    /// <param name="name">The file name.</param>
    /// <returns>The container.</returns>
    /// <exception cref="InvalidDataException">The file did not open.</exception>
    private static MediaContainer Open(string name) =>
        MediaContainers.Open(PathOf(name)) ?? throw new InvalidDataException($"{name} did not open.");

    /// <summary>Decodes a whole file.</summary>
    /// <param name="name">The file name.</param>
    /// <returns>All the sound.</returns>
    private static PcmBuffer Decode(string name)
    {
        using var container = Open(name);
        using var decoder = Required.Value(AudioDecoders.Create(container.Tracks[0]));
        var packet = new MediaPacket();
        var pcm = new PcmBuffer();
        while (container.ReadPacket(packet))
        {
            decoder.Decode(packet, pcm);
        }

        return pcm;
    }

    /// <summary>Works out how far above the error the reference sound is, over the samples both sounds have.</summary>
    /// <param name="decoded">The decoded sound.</param>
    /// <param name="reference">The reference.</param>
    /// <returns>The ratio of the sound's energy to the error's energy, in decibels.</returns>
    private static double SignalToError(ReadOnlySpan<float> decoded, ReadOnlySpan<float> reference)
    {
        var count = Math.Min(decoded.Length, reference.Length);
        double signal = 0;
        double error = 0;
        for (var index = 0; index < count; index++)
        {
            var difference = decoded[index] - reference[index];
            signal += reference[index] * reference[index];
            error += difference * difference;
        }

        return error == 0 ? double.PositiveInfinity : DecibelsPerDecade * Math.Log10(signal / error);
    }
}
