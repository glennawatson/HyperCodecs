// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Containers.Flv;

namespace HyperCodecs.Tests;

/// <summary>Checks the onMetaData reader against the script data values of Adobe's Video File Format Specification version 10.1, Annex E.</summary>
public sealed class FlvMetadataTests
{
    /// <summary>The width written before each damaged value.</summary>
    private const int Width = 64;

    /// <summary>Checks that a value cut off at the end of the tag stops the read but keeps the width read before it.</summary>
    /// <param name="damaged">The damaged value's bytes, type first, ending where the tag ends.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(new byte[] { 0x00, 0x00, 0x00 })]
    [Arguments(new byte[] { 0x08, 0x00 })]
    [Arguments(new byte[] { 0x0C, 0x00, 0x00 })]
    [Arguments(new byte[] { 0x03 })]
    [Arguments(new byte[] { 0x03, 0x00, 0x00 })]
    [Arguments(new byte[] { 0x03, 0x00, 0x00, 0x05 })]
    [Arguments(new byte[] { 0x03, 0x00, 0x01, 0x62, 0x04 })]
    [Arguments(new byte[] { 0x0A, 0x00 })]
    [Arguments(new byte[] { 0x0A, 0x00, 0x00, 0x00, 0x01, 0x04 })]
    public async Task Read_ValueCutOffAtEnd_KeepsEarlierProperties(byte[] damaged)
    {
        byte[] data = [.. Header(), .. Property("width", Width), .. Name("a"), .. damaged];
        var metadata = FlvMetadata.Read(data);
        await Assert.That(metadata).IsNotNull();
        await Assert.That(Required.Value(metadata).Width).IsEqualTo(Width);
        await Assert.That(metadata.Value.Height).IsEqualTo(0);
    }

    /// <summary>Checks the numbers that are not usable as a dimension or a duration.</summary>
    /// <param name="value">The number.</param>
    /// <param name="dimension">The expected dimension.</param>
    /// <param name="duration">The expected duration.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(640D, 640, 640D)]
    [Arguments(0.5D, 0, 0.5D)]
    [Arguments(0D, 0, 0D)]
    [Arguments(-1D, 0, 0D)]
    [Arguments(4e6D, 4_000_000, 4e6D)]
    [Arguments(5e6D, 5_000_000, 0D)]
    [Arguments(3e9D, 0, 0D)]
    [Arguments(double.PositiveInfinity, 0, 0D)]
    [Arguments(double.NaN, 0, 0D)]
    public async Task ToDimensionAndDuration_RejectUnusableNumbers(double value, int dimension, double duration)
    {
        await Assert.That(FlvMetadata.ToDimension(value)).IsEqualTo(dimension);
        await Assert.That(FlvMetadata.ToDuration(value)).IsEqualTo(duration);
    }

    /// <summary>Writes the script tag's method name and the start of an object.</summary>
    /// <returns>The bytes.</returns>
    private static byte[] Header() => [0x02, .. Name("onMetaData"), 0x03];

    /// <summary>Writes a property whose value is a number.</summary>
    /// <param name="name">The property name.</param>
    /// <param name="value">The number.</param>
    /// <returns>The encoded property.</returns>
    private static byte[] Property(string name, double value)
    {
        var number = new byte[sizeof(double)];
        BinaryPrimitives.WriteDoubleBigEndian(number, value);
        return [.. Name(name), 0x00, .. number];
    }

    /// <summary>Writes a string with a 16-bit length.</summary>
    /// <param name="name">The string.</param>
    /// <returns>The encoded string.</returns>
    private static byte[] Name(string name) => [0x00, (byte)name.Length, .. System.Text.Encoding.ASCII.GetBytes(name)];
}
