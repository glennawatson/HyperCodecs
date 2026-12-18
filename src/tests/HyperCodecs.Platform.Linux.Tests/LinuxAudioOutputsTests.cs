// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Platform.Audio;

namespace HyperCodecs.Tests;

/// <summary>Checks the Linux sound output on a machine that may have no sound server.</summary>
public sealed class LinuxAudioOutputsTests
{
    /// <summary>The sample rate asked of the sound output.</summary>
    private const int SampleRate = 48_000;

    /// <summary>The channels asked of the sound output.</summary>
    private const int Channels = 2;

    /// <summary>The samples in the chunk written to the sound output.</summary>
    private const int ChunkSamples = 960;

    /// <summary>The Linux sound output reports that it cannot start instead of throwing, and refuses writes until it starts.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task LinuxAudioOutput_NeverThrowsWithoutAServer()
    {
        using var output = PlatformAudioOutputs.Create();
        await Assert.That(output).IsNotNull();
        var samples = new float[ChunkSamples * Channels];

        var written = Required.Value(output).Write(samples, CancellationToken.None);
        var started = output.Start(SampleRate, Channels);

        await Assert.That(written).IsFalse();
        if (started)
        {
            await Assert.That(output.Write(samples, CancellationToken.None)).IsTrue();
        }
    }
}
