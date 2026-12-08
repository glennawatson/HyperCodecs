// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Bmp;

namespace HyperCodecs.Tests;

/// <summary>Checks which pixel depths each BMP compression method accepts.</summary>
public sealed class BmpHeaderTests
{
    /// <summary>The size of a BITMAPINFOHEADER.</summary>
    private const int InformationLength = 40;

    /// <summary>Accepts the documented depth of each compression method.</summary>
    /// <param name="compression">The compression code.</param>
    /// <param name="depth">The bits per pixel.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0U, 1)]
    [Arguments(0U, 4)]
    [Arguments(0U, 8)]
    [Arguments(0U, 16)]
    [Arguments(0U, 24)]
    [Arguments(0U, 32)]
    [Arguments(1U, 8)]
    [Arguments(2U, 4)]
    [Arguments(3U, 16)]
    [Arguments(3U, 32)]
    [Arguments(4U, 0)]
    [Arguments(5U, 0)]
    [Arguments(6U, 16)]
    [Arguments(6U, 32)]
    public async Task Read_ValidDepth_ReturnsFormat(uint compression, int depth, CancellationToken cancellationToken)
    {
        var header = BmpHeader.Read(Create(compression, depth, 1), cancellationToken);
        await Assert.That(header.BitsPerPixel).IsEqualTo(depth);
    }

    /// <summary>Rejects a depth the compression method cannot store, and top-down storage of compressed rows.</summary>
    /// <param name="compression">The compression code.</param>
    /// <param name="depth">The bits per pixel.</param>
    /// <param name="height">The signed height.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0U, 2, 1)]
    [Arguments(0U, 0, 1)]
    [Arguments(1U, 4, 1)]
    [Arguments(2U, 8, 1)]
    [Arguments(3U, 24, 1)]
    [Arguments(4U, 8, 1)]
    [Arguments(6U, 24, 1)]
    [Arguments(1U, 8, -1)]
    public async Task Read_InvalidDepthOrOrder_Throws(uint compression, int depth, int height, CancellationToken cancellationToken)
    {
        var source = Create(compression, depth, height);
        await Assert.That(() => BmpHeader.Read(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a compression code that is not defined.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_UnknownCompression_Throws(CancellationToken cancellationToken)
    {
        var source = Create(0x07U, 0x08, 1);
        await Assert.That(() => BmpHeader.Read(source, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Builds a BITMAPINFOHEADER.</summary>
    /// <param name="compression">The compression code.</param>
    /// <param name="depth">The bits per pixel.</param>
    /// <param name="height">The signed height.</param>
    /// <returns>The header bytes.</returns>
    private static byte[] Create(uint compression, int depth, int height)
    {
        var source = new byte[InformationLength];
        BinaryPrimitives.WriteUInt32LittleEndian(source, InformationLength);
        BinaryPrimitives.WriteInt32LittleEndian(source.AsSpan(0x04), 1);
        BinaryPrimitives.WriteInt32LittleEndian(source.AsSpan(0x08), height);
        BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(0x0C), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(0x0E), (ushort)depth);
        BinaryPrimitives.WriteUInt32LittleEndian(source.AsSpan(0x10), compression);
        return source;
    }
}
