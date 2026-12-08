// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Compression.Zstandard;

namespace HyperCodecs.Tests;

/// <summary>Checks that the sequence encoder gives up cleanly at every destination size that is too small.</summary>
public sealed class ZstandardSequenceEncoderTests
{
    /// <summary>The size of a buffer that holds any stream these checks write.</summary>
    private const int RoomyBuffer = 256;

    /// <summary>The distance of the first match.</summary>
    private const int NearDistance = 200;

    /// <summary>The distance of the second match.</summary>
    private const int MiddleDistance = 1_000;

    /// <summary>The distance of the third match.</summary>
    private const int FarDistance = 70_000;

    /// <summary>Returns zero for every destination too small for the stream and the exact length for every one that is big enough.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task that completes after checking every size.</returns>
    [Test]
    public async Task Write_EveryDestinationSize_ReturnsZeroUntilTheStreamFits(CancellationToken cancellationToken)
    {
        ZstandardEncodeMatch[] matches = [new(0, 0x0A, 0x05, NearDistance), new(0x0F, 0x02, 0x14, MiddleDistance), new(0x28, 0, 0x08, FarDistance), new(0x30, 1, 0x04, NearDistance)];
        var needed = ZstandardSequenceEncoder.Write(matches, new byte[RoomyBuffer], cancellationToken);
        var wrong = 0;

        for (var size = 0; size < needed + RoomyBuffer; size++)
        {
            var written = ZstandardSequenceEncoder.Write(matches, new byte[size], cancellationToken);
            wrong += written == (size >= needed ? needed : 0) ? 0 : 1;
        }

        await Assert.That(needed).IsGreaterThan(0);
        await Assert.That(wrong).IsEqualTo(0);
    }
}
