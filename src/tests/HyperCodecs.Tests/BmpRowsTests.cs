// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks rows of uncompressed 32-bit BMP pixels, huge run-length rasters and full 256-colour run-length palettes.</summary>
public sealed class BmpRowsTests
{
    /// <summary>The size of a BITMAPINFOHEADER.</summary>
    private const int InformationLength = 40;

    /// <summary>The bits in a pixel of a 32-bit bitmap.</summary>
    private const ushort DoubleWordDepth = 32;

    /// <summary>The bits in a palette index.</summary>
    private const ushort IndexDepth = 8;

    /// <summary>The compression code with explicit channel masks.</summary>
    private const uint BitFields = 3;

    /// <summary>The compression code for eight-bit run-length encoding.</summary>
    private const uint RunLength8 = 1;

    /// <summary>The side of a bitmap with more pixels than a span can hold.</summary>
    private const int HugeSide = 0x10000;

    /// <summary>The number of entries in a full palette.</summary>
    private const int FullPalette = 256;

    /// <summary>The bytes in a palette entry of a DIB.</summary>
    private const int EntryBytes = 4;

    /// <summary>The bytes in a palette entry given to the encoder.</summary>
    private const int ColorBytes = 3;

    /// <summary>Drops the unused fourth byte of 32-bit pixels and swaps red and blue.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeDib_UncompressedThirtyTwoBit_SwapsRedAndBlue(CancellationToken cancellationToken)
    {
        var dib = CreateDoubleWord();
        var rgba = new byte[ImageSize.PixelBytes];
        _ = BmpImages.DecodeDib(dib, rgba, cancellationToken);
        var raster = BmpImages.OpenRasterDib(dib, cancellationToken);
        var rgb = new byte[raster.ByteCount];
        raster.Decode(rgb, cancellationToken);
        byte[] expected = [0x30, 0x20, 0x10];
        await Assert.That(rgba.AsSpan(0, expected.Length).SequenceEqual(expected)).IsTrue();
        await Assert.That(rgb.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Extracts three colour channels from 32-bit pixels that use explicit masks.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OpenRasterDib_ThirtyTwoBitMasks_ExtractsRedGreenBlue(CancellationToken cancellationToken)
    {
        const int MaskBytes = 12;
        var dib = new byte[InformationLength + MaskBytes + EntryBytes];
        BinaryPrimitives.WriteUInt32LittleEndian(dib, InformationLength);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(0x04), 1);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(0x08), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(0x0C), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(0x0E), DoubleWordDepth);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(0x10), BitFields);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(InformationLength), 0x00FF0000);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(InformationLength + 0x04), 0x0000FF00);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(InformationLength + 0x08), 0x000000FF);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(InformationLength + MaskBytes), 0x00102030);
        var raster = BmpImages.OpenRasterDib(dib, cancellationToken);
        var rgb = new byte[raster.ByteCount];
        raster.Decode(rgb, cancellationToken);
        byte[] expected = [0x10, 0x20, 0x30];
        await Assert.That(rgb.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Rejects run-length bitmaps whose decoded raster could not be held in one buffer.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ByteCount_HugeRunLengthBitmap_Throws(CancellationToken cancellationToken)
    {
        var dib = CreateHugeRunLength();
        await Assert.That(RasterByteCountThrows(dib, cancellationToken)).IsTrue();
        await Assert.That(IndexedByteCountThrows(dib, cancellationToken)).IsTrue();
    }

    /// <summary>Encodes a bitmap that uses all 256 palette entries.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeRunLength8_FullPalette_RoundTrips(CancellationToken cancellationToken)
    {
        var indices = new byte[FullPalette];
        var palette = new byte[FullPalette * ColorBytes];
        for (var index = 0; index < FullPalette; index++)
        {
            indices[index] = (byte)index;
            palette[index * ColorBytes] = (byte)index;
        }

        var output = new ArrayBufferWriter<byte>();
        BmpImages.EncodeRunLength8(indices, new(FullPalette, 1), palette, output, cancellationToken);
        var decoded = new byte[FullPalette * ImageSize.PixelBytes];
        await Assert.That(BmpImages.Decode(output.WrittenMemory, decoded, cancellationToken)).IsEqualTo(new(FullPalette, 1));
        await Assert.That(decoded[(FullPalette - 1) * ImageSize.PixelBytes]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Opens a run-length bitmap as a raster and reads how large it would be.</summary>
    /// <param name="dib">The DIB.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>Whether the byte count was rejected.</returns>
    private static bool RasterByteCountThrows(byte[] dib, CancellationToken cancellationToken)
    {
        var raster = BmpImages.OpenRasterDib(dib, cancellationToken);
        try
        {
            _ = raster.ByteCount;
            return false;
        }
        catch (InvalidDataException)
        {
            return true;
        }
    }

    /// <summary>Opens a run-length bitmap as an indexed image and reads how large it would be.</summary>
    /// <param name="dib">The DIB.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>Whether the byte count was rejected.</returns>
    private static bool IndexedByteCountThrows(byte[] dib, CancellationToken cancellationToken)
    {
        var image = BmpImages.OpenIndexedDib(dib, cancellationToken);
        try
        {
            _ = image.ByteCount;
            return false;
        }
        catch (InvalidDataException)
        {
            return true;
        }
    }

    /// <summary>Builds an uncompressed 32-bit DIB of one pixel.</summary>
    /// <returns>The DIB.</returns>
    private static byte[] CreateDoubleWord()
    {
        var dib = new byte[InformationLength + EntryBytes];
        BinaryPrimitives.WriteUInt32LittleEndian(dib, InformationLength);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(0x04), 1);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(0x08), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(0x0C), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(0x0E), DoubleWordDepth);
        byte[] pixel = [0x10, 0x20, 0x30, 0x40];
        pixel.CopyTo(dib, InformationLength);
        return dib;
    }

    /// <summary>Builds a run-length DIB that declares far more pixels than it stores.</summary>
    /// <returns>The DIB.</returns>
    private static byte[] CreateHugeRunLength()
    {
        var dib = new byte[InformationLength + (FullPalette * EntryBytes) + sizeof(ushort)];
        BinaryPrimitives.WriteUInt32LittleEndian(dib, InformationLength);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(0x04), HugeSide);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(0x08), HugeSide);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(0x0C), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(0x0E), IndexDepth);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(0x10), RunLength8);
        dib[^1] = 0x01;
        return dib;
    }
}
