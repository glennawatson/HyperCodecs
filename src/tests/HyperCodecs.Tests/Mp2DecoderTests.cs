// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>
/// Checks layer 1 and 2 decoding against FFmpeg's decode of the same files, kept next to each file as 16 bit FLAC. The files named
/// built are made from random but allowed coded values by <see cref="Mp2TestFrames"/>, so every allocation table, quantization class and
/// joint stereo bound is covered; the others come from the FFmpeg and twolame encoders.
/// </summary>
public sealed class Mp2DecoderTests
{
    /// <summary>Checks that the decoded sound agrees with the reference to within the tolerance.</summary>
    /// <param name="name">The file name without its extension.</param>
    /// <param name="extension">The extension of the file.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("mp2-stereo-44100-192k", ".mp2")]
    [Arguments("mp2-stereo-44100-128k", ".mp2")]
    [Arguments("mp2-stereo-48000-96k", ".mp2")]
    [Arguments("mp2-mono-32000-48k", ".mp2")]
    [Arguments("mp2-stereo-22050-64k", ".mp2")]
    [Arguments("mp2-mono-16000-32k", ".mp2")]
    [Arguments("mp2-mono-24000-48k", ".mp2")]
    [Arguments("mp2-mono-48000-160k", ".mp2")]
    [Arguments("mp2-stereo-44100-384k", ".mp2")]
    [Arguments("mp2-joint-48000-64k", ".mp2")]
    [Arguments("mp2-joint-22050-48k", ".mp2")]
    [Arguments("mp2-dual-44100-192k", ".mp2")]
    [Arguments("mp2-crc-44100-128k", ".mp2")]
    [Arguments("mp2fixed-stereo-44100-128k", ".mp2")]
    [Arguments("mp2-built-joint-44100-384k", ".mp2")]
    [Arguments("mp2-built-mono-44100-192k", ".mp2")]
    [Arguments("mp2-built-dual-48000-384k", ".mp2")]
    [Arguments("mp2-built-stereo-32000-256k", ".mp2")]
    [Arguments("mp2-built-crc-48000-224k", ".mp2")]
    [Arguments("mp2-built-lsf-24000-160k", ".mp2")]
    [Arguments("mp2-built-padded-44100-224k", ".mp2")]
    [Arguments("mp2-built-mono-16000-64k", ".mp2")]
    [Arguments("mp2-built-stereo-44100-64k", ".mp2")]
    [Arguments("mp2-built-stereo-32000-96k", ".mp2")]
    [Arguments("mp2-built-stereo-44100-160k", ".mp2")]
    [Arguments("mp1-stereo-44100-384k", ".mp1")]
    [Arguments("mp1-mono-48000-192k", ".mp1")]
    [Arguments("mp1-joint-32000-256k", ".mp1")]
    [Arguments("mp1-dual-44100-448k", ".mp1")]
    [Arguments("mp1-crc-44100-384k", ".mp1")]
    [Arguments("mp1-lsf-22050-128k", ".mp1")]
    [Arguments("mp1-lsf-16000-64k", ".mp1")]
    [Arguments("mp1-padded-44100-192k", ".mp1")]
    public async Task DecodedSound_AgreesWithTheReference(string name, string extension)
    {
        var decoded = AudioTestFiles.Decode(name + extension, CancellationToken.None);
        var reference = AudioTestFiles.Decode($"{name}.reference.flac", CancellationToken.None);

        await Assert.That(decoded.Count).IsEqualTo(reference.Count);
        await Assert.That(AudioTestFiles.LargestDifference(decoded.Samples, reference.Samples)).IsLessThanOrEqualTo(AudioTestFiles.Tolerance);
    }

    /// <summary>Checks that the reference decodes to the SHA-256 of FFmpeg's 16 bit output kept beside each file.</summary>
    /// <param name="name">The file name without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("mp2-stereo-44100-192k")]
    [Arguments("mp2-built-joint-44100-384k")]
    [Arguments("mp1-stereo-44100-384k")]
    public async Task Reference_MatchesTheKeptHash(string name)
    {
        var reference = AudioTestFiles.Decode($"{name}.reference.flac", CancellationToken.None);
        var expected = (await File.ReadAllTextAsync(AudioTestFiles.PathOf($"{name}.sha256"))).Trim();

        await Assert.That(AudioTestFiles.HashAsSixteenBit(reference.Samples)).IsEqualTo(expected);
    }
}
