// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks the common behavior of different media containers.</summary>
internal static class ContainerTestChecks
{
    /// <summary>Checks that an audio track produces more than a minimum number of samples.</summary>
    /// <param name="path">The container fixture path.</param>
    /// <param name="track">The audio track index.</param>
    /// <param name="minimumSamples">The lower bound for the sample count.</param>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>A task representing the asynchronous assertion.</returns>
    internal static async Task SoundDecodesAsync(string path, int track, int minimumSamples, CancellationToken cancellationToken)
    {
        using var container = Required.Value(MediaContainers.Open(path));
        var samples = AudioTestFiles.DecodeTrack(container, track, cancellationToken);
        await Assert.That(samples.Count).IsGreaterThan(minimumSamples);
    }

    /// <summary>Checks that repeated disposal is harmless and prevents reading and seeking.</summary>
    /// <param name="path">The container fixture path.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    internal static async Task RejectOperationsAfterDisposalAsync(string path)
    {
        var container = Required.Value(MediaContainers.Open(path));
        var packet = new MediaPacket();
        container.Dispose();
        container.Dispose();
        await Assert.That(() => container.ReadPacket(packet)).Throws<ObjectDisposedException>();
        await Assert.That(() => container.Seek(TimeSpan.Zero)).Throws<ObjectDisposedException>();
    }
}
