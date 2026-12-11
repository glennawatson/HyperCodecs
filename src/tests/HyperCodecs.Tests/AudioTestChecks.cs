// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks duration, seeking and sound against the decoder output or an independent reference.</summary>
internal static class AudioTestChecks
{
    /// <summary>Compares a mixed container's first audio track against its independent reference.</summary>
    /// <param name="name">The coded fixture.</param>
    /// <param name="reference">The reference fixture.</param>
    /// <param name="endSlack">The allowed difference in decoded sample count.</param>
    /// <param name="minimumSignalToError">The least permitted ratio in decibels.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    internal static async Task MatchesReferenceAsync(string name, string reference, int endSlack, double minimumSignalToError, CancellationToken cancellationToken)
    {
        var decoded = AudioTestFiles.DecodeAudioTrack(name, cancellationToken);
        var expected = AudioTestFiles.DecodeAudioTrack(reference, cancellationToken);

        await Assert.That(Math.Abs(decoded.Count - expected.Count)).IsLessThanOrEqualTo(endSlack);
        await Assert.That(AudioTestMetrics.SignalToError(decoded.Samples, expected.Samples)).IsGreaterThanOrEqualTo(minimumSignalToError);
    }

    /// <summary>Checks the reported duration to within one sample period.</summary>
    /// <param name="name">The audio fixture.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    internal static async Task DurationMatchesAsync(string name, CancellationToken cancellationToken)
    {
        using var container = AudioTestFiles.Open(name);
        var track = container.Tracks[0];
        var decoded = AudioTestFiles.Decode(name, cancellationToken);

        var seconds = (double)decoded.Count / track.Channels / track.SampleRate;
        await Assert.That(container.Duration.TotalSeconds).IsEqualTo(seconds).Within(1D / track.SampleRate);
    }

    /// <summary>Checks that a seek and a full decode produce the same tail samples.</summary>
    /// <param name="name">The audio fixture.</param>
    /// <param name="position">The target playback time.</param>
    /// <param name="tailSamples">The number of samples to compare per channel.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    internal static async Task SeekMatchesAsync(string name, TimeSpan position, int tailSamples, CancellationToken cancellationToken)
    {
        var whole = AudioTestFiles.Decode(name, cancellationToken);
        using var container = AudioTestFiles.Open(name);
        await Assert.That(container.Seek(position)).IsTrue();
        var pcm = AudioTestFiles.Decode(container, cancellationToken);

        var tail = tailSamples * container.Tracks[0].Channels;
        await Assert.That(pcm.Samples[^tail..].SequenceEqual(whole.Samples[^tail..])).IsTrue();
    }
}
