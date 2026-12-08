// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks how packets of NAL units written with start codes or with lengths are listed.</summary>
public sealed class NetworkAbstractionLayerUnitListingTests
{
    /// <summary>The bytes of a NAL unit the tests list.</summary>
    private const byte Marker = 0x65;

    /// <summary>The length of the NAL units the tests list: the marker and one byte after it.</summary>
    private const int UnitLength = 2;

    /// <summary>A length that runs past the end of the packet.</summary>
    private const int OversizedLength = 9;

    /// <summary>Checks that a length of one, two or three bytes is read.</summary>
    /// <param name="lengthSize">The bytes of each length.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    public async Task ListLengthPrefixed_ReadsEveryLengthSize(int lengthSize)
    {
        byte[] length = [.. new byte[lengthSize - 1], UnitLength];
        byte[] packet = [.. length, Marker, 1, .. length, Marker, 2];
        List<NalRange> ranges = [];

        await Assert.That(NetworkAbstractionLayerUnits.ListLengthPrefixed(packet, lengthSize, ranges)).IsTrue();
        await Assert.That(ranges).Count().IsEqualTo(UnitLength);
        await Assert.That(ranges[1].Offset).IsEqualTo(lengthSize + UnitLength + lengthSize);
        await Assert.That(ranges[1].Length).IsEqualTo(UnitLength);
    }

    /// <summary>Checks that a length that is zero, runs past the packet, or leaves bytes over is refused.</summary>
    /// <param name="kind">Which fault the packet has.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("Zero")]
    [Arguments("Long")]
    [Arguments("Leftover")]
    public async Task ListLengthPrefixed_BadLength_IsRefused(string kind)
    {
        byte[] packet = kind switch
        {
            "Zero" => [0, 0, 0, 0],
            "Long" => [0, 0, 0, OversizedLength, Marker],
            _ => [0, 0, 0, 1, Marker, 0],
        };
        List<NalRange> ranges = [];

        await Assert.That(NetworkAbstractionLayerUnits.ListLengthPrefixed(packet, sizeof(int), ranges)).IsFalse();
    }

    /// <summary>Checks that start codes with nothing between them hold no unit and that data with no start code holds none.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ListByteStream_SkipsEmptyUnitsAndDataWithoutStartCodes()
    {
        byte[] withEmpty = [0, 0, 1, 0, 0, 1, Marker, 7, 0, 0, 0];
        byte[] withoutStart = [Marker, 1, 2, 3];
        List<NalRange> ranges = [];

        NetworkAbstractionLayerUnits.ListByteStream(withEmpty, ranges);
        await Assert.That(ranges).Count().IsEqualTo(1);
        await Assert.That(ranges[0].Length).IsEqualTo(UnitLength);

        NetworkAbstractionLayerUnits.ListByteStream(withoutStart, ranges);
        await Assert.That(ranges).Count().IsEqualTo(0);
    }

    /// <summary>Checks that the listing picks length prefixes or start codes by the length size.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task List_PicksTheKindOfPacketByTheLengthSize()
    {
        byte[] startCodes = [0, 0, 1, Marker, 1];
        List<NalRange> ranges = [];

        await Assert.That(NetworkAbstractionLayerUnits.List(startCodes, 0, ranges)).IsTrue();
        await Assert.That(ranges).Count().IsEqualTo(1);
        await Assert.That(NetworkAbstractionLayerUnits.List(startCodes, sizeof(int), ranges)).IsFalse();
    }
}
