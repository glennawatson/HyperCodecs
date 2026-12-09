// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Tga;

/// <summary>Writes raw or run-length encoded Truevision TGA 2.0 images with straight alpha.</summary>
internal static class TgaEncoder
{
    /// <summary>The byte count of the TGA file header.</summary>
    private const int HeaderLength = 18;

    /// <summary>The offset of image type, field 3.</summary>
    private const int ImageTypeOffset = 2;

    /// <summary>The image type for run-length encoded true-colour samples.</summary>
    private const int RunLengthTrueColor = 10;

    /// <summary>The offset of the width in Image Specification, field 5.</summary>
    private const int WidthOffset = 12;

    /// <summary>The offset of the height in Image Specification, field 5.</summary>
    private const int HeightOffset = 14;

    /// <summary>The offset of the pixel depth in Image Specification, field 5.</summary>
    private const int PixelDepthOffset = 16;

    /// <summary>The offset of the image descriptor in Image Specification, field 5.</summary>
    private const int DescriptorOffset = 17;

    /// <summary>The upper-left origin bit in the image descriptor.</summary>
    private const int TopLeftOrigin = 0x20;

    /// <summary>The size of the TGA 2.0 Extension Area, field 10.</summary>
    private const int ExtensionLength = 495;

    /// <summary>The offset of the software version letter, the last byte of field 17.</summary>
    private const int VersionLetterOffset = 469;

    /// <summary>The offset of Attributes Type, field 24, in the Extension Area.</summary>
    private const int AttributesTypeOffset = ExtensionLength - 1;

    /// <summary>The value of Attributes Type for useful, non-premultiplied alpha.</summary>
    private const byte StraightAlpha = 3;

    /// <summary>The byte count of the TGA File Footer.</summary>
    private const int FooterLength = 26;

    /// <summary>The offset of the signature after the two offset fields in the TGA File Footer.</summary>
    private const int SignatureOffset = sizeof(uint) + sizeof(uint);

    /// <summary>Writes a top-down packed RGBA8 raster as uncompressed BGRA8.</summary>
    /// <param name="pixels">The validated input raster in straight RGBA8 order.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="destination">The receiver of the encoded file.</param>
    /// <param name="cancellationToken">Cancels between scanlines.</param>
    /// <exception cref="ArgumentOutOfRangeException">A dimension exceeds the TGA 16-bit limit.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        EncodeCore(pixels, size, destination, runLength: false, cancellationToken);

    /// <summary>Writes a top-down packed RGBA8 raster as run-length encoded BGRA8.</summary>
    /// <param name="pixels">The validated input raster in straight RGBA8 order.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="destination">The receiver of the encoded file.</param>
    /// <param name="cancellationToken">Cancels writing the file.</param>
    /// <exception cref="ArgumentOutOfRangeException">A dimension exceeds the TGA 16-bit limit.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void EncodeRunLength(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        EncodeCore(pixels, size, destination, runLength: true, cancellationToken);

    /// <summary>Writes a type 2 or type 10 raster with its straight-alpha extension.</summary>
    /// <param name="pixels">The validated input raster in straight RGBA8 order.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="destination">The receiver of the encoded file.</param>
    /// <param name="runLength">Whether the raster uses run-length packets.</param>
    /// <param name="cancellationToken">Cancels writing the file.</param>
    private static void EncodeCore(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, bool runLength, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, (int)ushort.MaxValue);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Height, (int)ushort.MaxValue);
        var raster = pixels[..size.RedGreenBlueAlphaByteCount];
        WriteHeader(size, destination, runLength ? RunLengthTrueColor : TgaHeader.TrueColor);
        var rasterBytes = WriteRows(raster, size.Width * ImageSize.PixelBytes, destination, runLength, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        WriteTrailer(destination, HeaderLength + rasterBytes);
    }

    /// <summary>Writes the file header for an unmapped 32-bit true-colour image.</summary>
    /// <param name="size">The dimensions as unsigned 16-bit values.</param>
    /// <param name="destination">The receiver of the header bytes.</param>
    /// <param name="imageType">The true-colour image type.</param>
    private static void WriteHeader(ImageSize size, IBufferWriter<byte> destination, int imageType)
    {
        // TGA FILE HEADER: Image Type - Field 3; Image Specification - Field 5.
        var header = destination.GetSpan(HeaderLength)[..HeaderLength];
        header.Clear();
        header[ImageTypeOffset] = (byte)imageType;
        BinaryPrimitives.WriteUInt16LittleEndian(header[WidthOffset..], (ushort)size.Width);
        BinaryPrimitives.WriteUInt16LittleEndian(header[HeightOffset..], (ushort)size.Height);
        header[PixelDepthOffset] = TgaHeader.BlueGreenRedAlphaDepth;
        header[DescriptorOffset] = TopLeftOrigin | TgaHeader.ByteBits;
        destination.Advance(HeaderLength);
    }

    /// <summary>Writes one BGRA scanline at a time without buffering the raster.</summary>
    /// <param name="pixels">The input raster in straight RGBA8 order.</param>
    /// <param name="rowBytes">The number of bytes per scanline.</param>
    /// <param name="destination">The receiver of the raster bytes.</param>
    /// <param name="runLength">Whether the raster uses run-length packets.</param>
    /// <param name="cancellationToken">Cancels between scanlines.</param>
    /// <returns>The encoded raster length before the extension area.</returns>
    private static uint WriteRows(ReadOnlySpan<byte> pixels, int rowBytes, IBufferWriter<byte> destination, bool runLength, CancellationToken cancellationToken)
    {
        var written = 0U;
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = pixels[..rowBytes];
            written += (uint)(runLength
                ? TgaRunLengthWriter.WriteRow(row, destination, cancellationToken)
                : WriteRawRow(row, destination));
            pixels = pixels[rowBytes..];
        }

        return written;
    }

    /// <summary>Writes uncompressed BGRA samples for one scanline.</summary>
    /// <param name="row">The input RGBA scanline.</param>
    /// <param name="destination">The receiver of the raster bytes.</param>
    /// <returns>The number of bytes written.</returns>
    private static int WriteRawRow(ReadOnlySpan<byte> row, IBufferWriter<byte> destination)
    {
        TgaBlueGreenRed.SwapRedBlue(row, destination.GetSpan(row.Length)[..row.Length]);
        destination.Advance(row.Length);
        return row.Length;
    }

    /// <summary>Writes the Extension Area and the TGA File Footer with no optional tables.</summary>
    /// <param name="destination">The receiver of the extension and footer bytes.</param>
    /// <param name="extensionOffset">The file offset of the Extension Area.</param>
    private static void WriteTrailer(IBufferWriter<byte> destination, uint extensionOffset)
    {
        const int TrailerLength = ExtensionLength + FooterLength;
        var trailer = destination.GetSpan(TrailerLength)[..TrailerLength];
        trailer.Clear();

        // EXTENSION AREA: Extension Size - Field 10; Attributes Type - Field 24.
        BinaryPrimitives.WriteUInt16LittleEndian(trailer, ExtensionLength);

        // Software Version - Field 17: an unused version letter is an ASCII space.
        trailer[VersionLetterOffset] = (byte)' ';
        trailer[AttributesTypeOffset] = StraightAlpha;

        // TGA FILE FOOTER: Extension Area Offset - Field 28; Signature - Field 30.
        var footer = trailer[ExtensionLength..];
        BinaryPrimitives.WriteUInt32LittleEndian(footer, extensionOffset);
        "TRUEVISION-XFILE.\0"u8.CopyTo(footer[SignatureOffset..]);
        destination.Advance(TrailerLength);
    }
}
