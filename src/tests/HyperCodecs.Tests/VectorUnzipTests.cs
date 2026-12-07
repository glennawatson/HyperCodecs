// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;
using HyperCodecs.Compat;

namespace HyperCodecs.Tests;

/// <summary>Checks the pixel-lane order of the portable vector unzip helpers.</summary>
public sealed class VectorUnzipTests
{
    /// <summary>Checks lane order with or without hardware acceleration.</summary>
    /// <param name="width">The size in bytes of each selected lane.</param>
    /// <param name="cancellationToken">Cancels verification.</param>
    /// <returns>A task that completes when both halves of the unzip match.</returns>
    [Test]
    [Arguments(sizeof(byte))]
    [Arguments(sizeof(ushort))]
    [Arguments(sizeof(uint))]
    public async Task Separate_LaneWidths_PreservesByteOrder(int width, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var left = Vector128.Create((byte)0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F);
        var right = left + Vector128.Create((byte)Vector128<byte>.Count);
        VectorUnzip.Separate(left, right, width, out var even, out var odd);
        var evenOnly = width switch
        {
            sizeof(byte) => VectorUnzip.EvenLanes(left, right),
            sizeof(ushort) => VectorUnzip.EvenLanes(left.AsUInt16(), right.AsUInt16()).AsByte(),
            _ => VectorUnzip.EvenLanes(left.AsUInt32(), right.AsUInt32()).AsByte(),
        };
        await Assert.That(evenOnly).IsEqualTo(even);

        const int LanesPerPair = 2;
        for (var index = 0; index < Vector128<byte>.Count; index++)
        {
            var expected = (index / width * width * LanesPerPair) + (index % width);
            await Assert.That(even.GetElement(index)).IsEqualTo((byte)expected);
            await Assert.That(odd.GetElement(index)).IsEqualTo((byte)(expected + width));
        }
    }
}
