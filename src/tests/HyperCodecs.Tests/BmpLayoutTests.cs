// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks how BMP files with colour profiles, huge rows or missing image lengths are laid out.</summary>
public sealed class BmpLayoutTests
{
    /// <summary>The size of a BITMAPV5HEADER.</summary>
    private const int V5Length = 124;

    /// <summary>The size of a BITMAPINFOHEADER.</summary>
    private const int InformationLength = 40;

    /// <summary>The size of BITMAPFILEHEADER.</summary>
    private const int FileHeaderLength = 14;

    /// <summary>The bytes in the pixel row of a one-pixel 24-bit bitmap.</summary>
    private const int RowBytes = 4;

    /// <summary>The colour space code for a linked profile.</summary>
    private const uint LinkedProfile = 0x4C494E4B;

    /// <summary>The colour space code for an embedded profile.</summary>
    private const uint EmbeddedProfile = 0x4D424544;

    /// <summary>The compression code for an embedded JPEG.</summary>
    private const uint JpegCompression = 4;

    /// <summary>The colour space code for a calibrated bitmap.</summary>
    private const uint CalibratedRedGreenBlue = 0;

    /// <summary>The pixel colour used by the profile tests.</summary>
    private static readonly byte[] BluePixel = [0xFF, 0x00, 0x00, 0x00];

    /// <summary>Decodes a bitmap whose profile follows the pixels or sits between the header and the pixels.</summary>
    /// <param name="colorSpace">The colour space code.</param>
    /// <param name="profileBeforePixels">Whether the profile is stored before the pixels in a BMP file.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(LinkedProfile, false)]
    [Arguments(EmbeddedProfile, false)]
    [Arguments(LinkedProfile, true)]
    [Arguments(CalibratedRedGreenBlue, false)]
    public async Task Decode_ProfilePlacement_ReadsPixelsOnly(uint colorSpace, bool profileBeforePixels, CancellationToken cancellationToken)
    {
        var file = profileBeforePixels
            ? CreateFile(colorSpace, V5Length, RowBytes, BluePixel, [0xAA, 0xBB, 0xCC, 0xDD], pixelsFirst: false)
            : CreateFile(colorSpace, V5Length + RowBytes, RowBytes, BluePixel, [0xAA, 0xBB, 0xCC, 0xDD], pixelsFirst: true);

        var output = new byte[ImageSize.PixelBytes];
        await Assert.That(BmpImages.Decode(file, output, cancellationToken)).IsEqualTo(new(1, 1));
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("0000FFFF");
    }

    /// <summary>Rejects a profile that overlaps the header or the pixels, is empty, or lies outside the file.</summary>
    /// <param name="start">The profile offset from the start of the DIB.</param>
    /// <param name="length">The profile length.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x10U, (uint)RowBytes)]
    [Arguments((uint)(V5Length + RowBytes), 0x100U)]
    [Arguments((uint)(V5Length + RowBytes), 0U)]
    [Arguments((uint)V5Length, (uint)RowBytes)]
    [Arguments((uint)V5Length, 0x08U)]
    public async Task Decode_ProfileOutsideItsRegion_Throws(uint start, uint length, CancellationToken cancellationToken)
    {
        var file = CreateFile(LinkedProfile, start, length, BluePixel, [0xAA, 0xBB, 0xCC, 0xDD], pixelsFirst: true);
        var output = new byte[ImageSize.PixelBytes];
        await Assert.That(() => BmpImages.Decode(file, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a JPEG bitmap that does not declare the length of its image.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeDib_JpegWithoutImageLength_Throws(CancellationToken cancellationToken)
    {
        var dib = CreateDib(InformationLength, 1, 1, 0, JpegCompression, 0, 0x10);
        var output = new byte[ImageSize.PixelBytes];
        await Assert.That(() => BmpImages.DecodeDib(dib, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a row whose stored width does not fit in a span.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OpenRasterDib_RowLongerThanSpan_Throws(CancellationToken cancellationToken)
    {
        var dib = CreateDib(InformationLength, int.MaxValue, 1, 0x20, 0, RowBytes, 0x10);
        await Assert.That(() => OpenRaster(dib, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Opens a DIB as a raster without keeping the view.</summary>
    /// <param name="dib">The DIB.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    private static void OpenRaster(byte[] dib, CancellationToken cancellationToken) => _ = BmpImages.OpenRasterDib(dib, cancellationToken);

    /// <summary>Builds an information-header DIB with the given fields and zero-filled trailing bytes.</summary>
    /// <param name="headerLength">The header length.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="bitsPerPixel">The bits per pixel.</param>
    /// <param name="compression">The compression code.</param>
    /// <param name="imageLength">The declared image length.</param>
    /// <param name="trailing">The number of bytes after the header.</param>
    /// <returns>The DIB.</returns>
    private static byte[] CreateDib(int headerLength, int width, int height, int bitsPerPixel, uint compression, int imageLength, int trailing)
    {
        var dib = new byte[headerLength + trailing];
        BinaryPrimitives.WriteUInt32LittleEndian(dib, (uint)headerLength);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(0x04), width);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(0x08), height);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(0x0C), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(0x0E), (ushort)bitsPerPixel);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(0x10), compression);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(0x14), imageLength);
        return dib;
    }

    /// <summary>Builds a BMP file with a version 5 header, a 24-bit one-pixel image and a profile.</summary>
    /// <param name="colorSpace">The colour space code.</param>
    /// <param name="profileStart">The profile offset from the start of the DIB.</param>
    /// <param name="profileLength">The profile length.</param>
    /// <param name="pixel">The stored pixel row.</param>
    /// <param name="profile">The profile bytes.</param>
    /// <param name="pixelsFirst">Whether the pixels precede the profile in the file.</param>
    /// <returns>The BMP file.</returns>
    private static byte[] CreateFile(uint colorSpace, uint profileStart, uint profileLength, byte[] pixel, byte[] profile, bool pixelsFirst)
    {
        var dib = new byte[V5Length + pixel.Length + profile.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(dib, V5Length);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(0x04), 1);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(0x08), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(0x0C), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(0x0E), 0x18);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(0x38), colorSpace);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(0x70), profileStart);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(0x74), profileLength);
        var pixelOffset = pixelsFirst ? V5Length : V5Length + profile.Length;
        pixel.CopyTo(dib, pixelOffset);
        profile.CopyTo(dib, pixelsFirst ? V5Length + pixel.Length : V5Length);

        var file = new byte[FileHeaderLength + dib.Length];
        file[0] = (byte)'B';
        file[1] = (byte)'M';
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(0x02), (uint)file.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(0x0A), (uint)(FileHeaderLength + pixelOffset));
        dib.CopyTo(file, FileHeaderLength);
        return file;
    }
}
