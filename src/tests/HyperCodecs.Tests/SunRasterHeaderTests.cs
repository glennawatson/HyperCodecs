// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.SunRaster;

namespace HyperCodecs.Tests;

/// <summary>Checks the Sun rasterfile header rules for raster types, depths, colour maps and data lengths.</summary>
public sealed class SunRasterHeaderTests
{
    /// <summary>The magic number of a Sun rasterfile.</summary>
    private const uint Magic = 0x59A66A95;

    /// <summary>The width of the synthetic images.</summary>
    private const int Width = 4;

    /// <summary>The stored bytes of one eight-bit row of the synthetic images.</summary>
    private const int RowBytes = 4;

    /// <summary>The bits of a byte-indexed pixel.</summary>
    private const int ByteDepth = 8;

    /// <summary>The standard raster type.</summary>
    private const int Standard = 1;

    /// <summary>The run-length encoded raster type.</summary>
    private const int ByteEncoded = 2;

    /// <summary>The legacy raster type.</summary>
    private const int Old = 0;

    /// <summary>Rejects raster types, depths and colour map types the reader does not support.</summary>
    /// <param name="encoding">The raster type.</param>
    /// <param name="depth">The bits per pixel.</param>
    /// <param name="mapType">The colour map type.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(4, 8, 0)]
    [Arguments(Standard, 2, 0)]
    [Arguments(Standard, 0, 0)]
    [Arguments(Standard, 5, 0)]
    [Arguments(Standard, 9, 0)]
    [Arguments(Standard, 25, 0)]
    [Arguments(Standard, 33, 0)]
    [Arguments(Standard, 64, 0)]
    [Arguments(Standard, 8, 2)]
    public async Task Read_UnsupportedLayout_Throws(int encoding, int depth, int mapType, CancellationToken cancellationToken)
    {
        var source = Create(depth, RowBytes, encoding, mapType, 0);
        await Assert.That(() => SunRasterHeader.Read(source, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects colour map sizes and raster lengths that cannot describe the pixels.</summary>
    /// <param name="depth">The bits per pixel.</param>
    /// <param name="dataLength">The stored raster length.</param>
    /// <param name="encoding">The raster type.</param>
    /// <param name="mapType">The colour map type.</param>
    /// <param name="mapLength">The colour map length in bytes.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(8, RowBytes, Standard, 0, 3)]
    [Arguments(8, RowBytes, Standard, 1, -3)]
    [Arguments(8, RowBytes, Standard, 1, 4)]
    [Arguments(8, RowBytes, Standard, 1, 771)]
    [Arguments(1, 2, Standard, 1, 9)]
    [Arguments(8, 0, ByteEncoded, 0, 0)]
    [Arguments(8, RowBytes + 1, Standard, 0, 0)]
    [Arguments(8, RowBytes + 1, Old, 0, 0)]
    public async Task Read_InvalidMapOrLength_Throws(int depth, int dataLength, int encoding, int mapType, int mapLength, CancellationToken cancellationToken)
    {
        var source = Create(depth, dataLength, encoding, mapType, mapLength);
        await Assert.That(() => SunRasterHeader.Read(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Infers the raster length of a legacy file that stores zero.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_OldRasterWithZeroLength_InfersLength(CancellationToken cancellationToken)
    {
        var header = SunRasterHeader.Read(Create(ByteDepth, 0, Old, 0, 0), cancellationToken);
        await Assert.That(header.DataLength).IsEqualTo(RowBytes);
    }

    /// <summary>Builds a 32-byte header for a one-row image.</summary>
    /// <param name="depth">The bits per pixel.</param>
    /// <param name="dataLength">The stored raster length.</param>
    /// <param name="encoding">The raster type.</param>
    /// <param name="mapType">The colour map type.</param>
    /// <param name="mapLength">The colour map length in bytes.</param>
    /// <returns>The header bytes.</returns>
    private static byte[] Create(int depth, int dataLength, int encoding, int mapType, int mapLength)
    {
        var source = new byte[SunRasterHeader.HeaderBytes];
        BinaryPrimitives.WriteUInt32BigEndian(source, Magic);
        BinaryPrimitives.WriteInt32BigEndian(source.AsSpan(0x04), Width);
        BinaryPrimitives.WriteInt32BigEndian(source.AsSpan(0x08), 1);
        BinaryPrimitives.WriteInt32BigEndian(source.AsSpan(0x0C), depth);
        BinaryPrimitives.WriteInt32BigEndian(source.AsSpan(0x10), dataLength);
        BinaryPrimitives.WriteInt32BigEndian(source.AsSpan(0x14), encoding);
        BinaryPrimitives.WriteInt32BigEndian(source.AsSpan(0x18), mapType);
        BinaryPrimitives.WriteInt32BigEndian(source.AsSpan(0x1C), mapLength);
        return source;
    }
}
