// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Tests that slice headers round trip at every picture size class of Annex K.</summary>
public sealed class H263SliceHeadersTests
{
    /// <summary>The bytes of room for two headers.</summary>
    private const int Room = 32;

    /// <summary>The quantizer written in every header.</summary>
    private const int Quantizer = 7;

    /// <summary>The address of the second slice.</summary>
    private const int SecondAddress = 3;

    /// <summary>The macroblock columns the second slice spans.</summary>
    private const int SecondColumns = 2;

    /// <summary>Checks that a first and a second slice header read back as they were written.</summary>
    /// <param name="width">The picture width in samples.</param>
    /// <param name="height">The picture height in samples.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(128, 96)]
    [Arguments(176, 144)]
    [Arguments(352, 288)]
    [Arguments(704, 576)]
    [Arguments(1_408, 1_152)]
    public async Task ReadAndWrite_RectangularSlices_RoundTripTheRegion(int width, int height)
    {
        var format = new H263Format(width, height, 1);
        Span<byte> buffer = stackalloc byte[Room];
        var writer = new MostSignificantBitWriter(buffer);
        H263SliceHeaders.Write(ref writer, format, new(0, 1, Quantizer), first: true, 0);
        H263SliceHeaders.Write(ref writer, format, new(SecondAddress, SecondColumns, Quantizer), first: false, 0);
        _ = writer.Complete();
        var bits = new MostSignificantBitReader(buffer);
        var first = H263SliceHeaders.Read(ref bits, format, H263SliceMode.Rectangular, Quantizer, first: true);
        var second = H263SliceHeaders.Read(ref bits, format, H263SliceMode.Rectangular, Quantizer, first: false);
        await Assert.That(first.FirstAddress).IsEqualTo(0);
        await Assert.That(first.Columns).IsEqualTo(1);
        await Assert.That(second.FirstAddress).IsEqualTo(SecondAddress);
        await Assert.That(second.Columns).IsEqualTo(SecondColumns);
    }
}
