// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks that BMP channel masks must be present, distinct and inside the pixel.</summary>
public sealed class BmpMasksTests
{
    /// <summary>The size of a BITMAPINFOHEADER.</summary>
    private const int InformationLength = 40;

    /// <summary>The compression code with three channel masks.</summary>
    private const uint BitFields = 3;

    /// <summary>The compression code with four channel masks.</summary>
    private const uint AlphaBitFields = 6;

    /// <summary>The bytes of mask and pixel data after the header.</summary>
    private const int TrailingBytes = 0x14;

    /// <summary>Rejects a missing colour mask, overlapping masks and masks wider than a 16-bit sample.</summary>
    /// <param name="compression">The compression code.</param>
    /// <param name="depth">The bits per pixel.</param>
    /// <param name="red">The red mask.</param>
    /// <param name="green">The green mask.</param>
    /// <param name="blue">The blue mask.</param>
    /// <param name="alpha">The alpha mask.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(BitFields, 16, 0U, 0x03E0U, 0x001FU, 0U)]
    [Arguments(BitFields, 16, 0x7C00U, 0U, 0x001FU, 0U)]
    [Arguments(BitFields, 16, 0x7C00U, 0x03E0U, 0U, 0U)]
    [Arguments(AlphaBitFields, 16, 0x7C00U, 0x03E0U, 0x001FU, 0U)]
    [Arguments(BitFields, 16, 0x7C00U, 0x7C00U, 0x001FU, 0U)]
    [Arguments(BitFields, 16, 0x0001_7C00U, 0x03E0U, 0x001FU, 0U)]
    public async Task Decode_InvalidMasks_Throws(uint compression, int depth, uint red, uint green, uint blue, uint alpha, CancellationToken cancellationToken)
    {
        var dib = new byte[InformationLength + TrailingBytes];
        BinaryPrimitives.WriteUInt32LittleEndian(dib, InformationLength);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(0x04), 1);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(0x08), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(0x0C), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(0x0E), (ushort)depth);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(0x10), compression);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(InformationLength), red);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(InformationLength + 0x04), green);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(InformationLength + 0x08), blue);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(InformationLength + 0x0C), alpha);
        var output = new byte[ImageSize.PixelBytes];
        await Assert.That(() => BmpImages.DecodeDib(dib, output, cancellationToken)).Throws<InvalidDataException>();
    }
}
