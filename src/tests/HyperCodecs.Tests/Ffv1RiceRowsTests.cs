// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Video.Ffv1;

namespace HyperCodecs.Tests;

/// <summary>Tests how a Golomb-Rice plane is read from a slice.</summary>
public sealed class Ffv1RiceRowsTests
{
    /// <summary>The width and height of the test plane.</summary>
    private const int Side = 4;

    /// <summary>The width of a row, which needs one bit more than the byte of data holds.</summary>
    private const int Width = 3;

    /// <summary>The number of byte values a table covers.</summary>
    private const int ByteValues = 256;

    /// <summary>The tables a context is the sum of.</summary>
    private const int Tables = 5;

    /// <summary>The number of contexts that the tables give.</summary>
    private const int Contexts = 2;

    /// <summary>Checks that a plane with no data is refused instead of read as zeros.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadPlane_DataThatEndsInARow_ThrowsInvalidData() =>
        await Assert.That(static () => Read()).ThrowsExactly<InvalidDataException>();

    /// <summary>Reads a plane from an empty reader.</summary>
    private static void Read()
    {
        var bits = new MostSignificantBitReader([byte.MaxValue]);
        var plane = new Ffv1SliceDecoderPlane(new byte[Width * Side], Width, new(0, 0, 0, 0, Width, Side));
        var values = new int[Tables * ByteValues];
        values.AsSpan(0, ByteValues).Fill(1);
        var quantizer = new Ffv1QuantizationSet(values, Contexts, null);
        Span<Ffv1RiceState> models = [Ffv1RiceState.Initial, Ffv1RiceState.Initial];
        Ffv1RiceRows.ReadPlane(ref bits, plane, quantizer, models, new byte[Width], CancellationToken.None);
    }
}
