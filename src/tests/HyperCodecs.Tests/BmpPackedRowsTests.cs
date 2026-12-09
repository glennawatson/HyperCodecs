// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks that packed one-bit and four-bit rows may only name colours that the palette defines.</summary>
public sealed class BmpPackedRowsTests
{
    /// <summary>The size of a BITMAPINFOHEADER.</summary>
    private const int InformationLength = 40;

    /// <summary>The bytes in one palette entry.</summary>
    private const int EntryBytes = 4;

    /// <summary>The bytes in the padded row of the test bitmaps.</summary>
    private const int RowBytes = 4;

    /// <summary>Decodes rows whose indices stay inside a palette of the stated size.</summary>
    /// <param name="depth">The bits per pixel.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="entries">The number of palette entries.</param>
    /// <param name="rowHex">The stored row bytes in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, 8, 1, "00")]
    [Arguments(1, 5, 1, "00")]
    [Arguments(1, 5, 1, "04")]
    [Arguments(4, 2, 2, "01")]
    [Arguments(4, 3, 2, "0110")]
    [Arguments(4, 3, 2, "011F")]
    public async Task Decode_IndicesInsidePalette_Succeeds(int depth, int width, int entries, string rowHex, CancellationToken cancellationToken)
    {
        var dib = Create(depth, width, entries, Convert.FromHexString(rowHex));
        await Assert.That(DecodesIndices(dib, cancellationToken)).IsTrue();
    }

    /// <summary>Rejects rows that name a colour beyond the palette.</summary>
    /// <param name="depth">The bits per pixel.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="entries">The number of palette entries.</param>
    /// <param name="rowHex">The stored row bytes in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, 8, 1, "80")]
    [Arguments(1, 5, 1, "80")]
    [Arguments(4, 2, 2, "20")]
    [Arguments(4, 2, 2, "02")]
    [Arguments(4, 3, 2, "0120")]
    [Arguments(4, 3, 2, "2010")]
    public async Task Decode_IndexBeyondPalette_Throws(int depth, int width, int entries, string rowHex, CancellationToken cancellationToken)
    {
        var dib = Create(depth, width, entries, Convert.FromHexString(rowHex));
        await Assert.That(DecodesIndices(dib, cancellationToken)).IsFalse();
    }

    /// <summary>Opens the DIB as an indexed image and copies its packed indices.</summary>
    /// <param name="dib">The DIB.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether the indices were accepted.</returns>
    private static bool DecodesIndices(byte[] dib, CancellationToken cancellationToken)
    {
        var image = BmpImages.OpenIndexedDib(dib, cancellationToken);
        var output = new byte[image.ByteCount];
        try
        {
            image.Decode(output, cancellationToken);
            return true;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    /// <summary>Builds a one-row indexed DIB.</summary>
    /// <param name="depth">The bits per pixel.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="entries">The number of palette entries.</param>
    /// <param name="row">The packed row bytes, before padding.</param>
    /// <returns>The DIB.</returns>
    private static byte[] Create(int depth, int width, int entries, byte[] row)
    {
        var dib = new byte[InformationLength + (entries * EntryBytes) + RowBytes];
        BinaryPrimitives.WriteUInt32LittleEndian(dib, InformationLength);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(0x04), width);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(0x08), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(0x0C), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(0x0E), (ushort)depth);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(0x20), (uint)entries);
        row.CopyTo(dib, InformationLength + (entries * EntryBytes));
        return dib;
    }
}
