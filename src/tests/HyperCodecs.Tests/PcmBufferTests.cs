// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks how a sample buffer is trimmed.</summary>
public sealed class PcmBufferTests
{
    /// <summary>The samples to trim away.</summary>
    private const int TrimmedSamples = 3;

    /// <summary>The samples written to the trimmed buffer.</summary>
    private const int WrittenSamples = 5;

    /// <summary>A trim of more samples than the buffer holds.</summary>
    private const int TooMuch = 99;

    /// <summary>Checks that trimming drops samples from the end and never goes below none.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Trim_DropsSamplesFromTheEnd()
    {
        var buffer = new PcmBuffer();
        _ = buffer.Append(WrittenSamples);
        buffer.Trim(TrimmedSamples);
        await Assert.That(buffer.Count).IsEqualTo(WrittenSamples - TrimmedSamples);
        buffer.Trim(TooMuch);
        await Assert.That(buffer.Count).IsEqualTo(0);
    }
}
