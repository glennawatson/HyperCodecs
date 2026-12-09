// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Tga;

namespace HyperCodecs.Tests;

/// <summary>Checks which colour map and sample layouts the TGA header accepts.</summary>
public sealed class TgaHeaderTests
{
    /// <summary>The length of the fixed header.</summary>
    private const int HeaderLength = 18;

    /// <summary>The number of bytes of colour map in the synthetic files.</summary>
    private const int MapBytes = 16;

    /// <summary>Decides whether indexed headers with the given map and depth are supported.</summary>
    /// <param name="mapType">The colour map type byte.</param>
    /// <param name="mapStart">The first colour map index.</param>
    /// <param name="mapCount">The number of colour map entries.</param>
    /// <param name="mapDepth">The bits in each colour map entry.</param>
    /// <param name="pixelDepth">The bits in each pixel index.</param>
    /// <param name="expected">Whether the header is supported.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, 0, 4, 24, 8, true)]
    [Arguments(1, 0, 4, 24, 16, true)]
    [Arguments(1, 0, 4, 24, 24, false)]
    [Arguments(0, 0, 0, 0, 8, false)]
    [Arguments(1, 65_535, 2, 24, 8, false)]
    [Arguments(1, 65_535, 1, 24, 8, true)]
    [Arguments(1, 0, 4, 8, 8, false)]
    public async Task TryRead_IndexedHeader_ChecksMapAndDepth(int mapType, int mapStart, int mapCount, int mapDepth, int pixelDepth, bool expected)
    {
        var source = new byte[HeaderLength + MapBytes + 1];
        source[1] = (byte)mapType;
        source[2] = 1;
        BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(0x03), (ushort)mapStart);
        BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(0x05), (ushort)mapCount);
        source[7] = (byte)mapDepth;
        BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(0x0C), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(0x0E), 1);
        source[16] = (byte)pixelDepth;
        await Assert.That(TgaHeader.TryRead(source, out _)).IsEqualTo(expected);
    }
}
