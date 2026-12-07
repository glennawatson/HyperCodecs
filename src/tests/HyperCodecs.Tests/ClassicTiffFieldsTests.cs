// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Tests;

/// <summary>Checks the shared TIFF 6.0 directory entry and unsigned resolution layout.</summary>
public sealed class ClassicTiffFieldsTests
{
    /// <summary>Checks that the fields are little-endian and the returned span starts at the next entry.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteEntry_AppendsOneClassicEntry()
    {
        const uint SampleCount = 0x05060708;
        const uint Offset = 0x11223344;
        const byte Marker = 0xAB;
        Span<byte> bytes = stackalloc byte[ClassicTiffFields.EntryBytes + 1];
        var remaining = ClassicTiffFields.WriteEntry(bytes, TiffTag.StripOffsets, TiffFieldType.Long, SampleCount, Offset);
        remaining[0] = Marker;

        await Assert.That(Convert.ToHexString(bytes)).IsEqualTo("110104000807060544332211AB");
    }

    /// <summary>Checks that the stored resolution is an unsigned numerator followed by a denominator of one.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteResolution_UsesAnUnsignedRational()
    {
        const uint Resolution = 0x01020304;
        Span<byte> bytes = stackalloc byte[sizeof(uint) + sizeof(uint)];
        ClassicTiffFields.WriteResolution(bytes, Resolution);

        await Assert.That(Convert.ToHexString(bytes)).IsEqualTo("0403020101000000");
    }
}
