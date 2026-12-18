// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Tga;

/// <summary>The raster boundary and alpha interpretation supplied by the footer.</summary>
/// <param name="PixelEnd">The first byte after available raster data.</param>
/// <param name="Alpha">The stored attribute interpretation.</param>
internal readonly record struct TgaFooter(int PixelEnd, TgaAlpha Alpha)
{
    /// <summary>The byte count of the two offsets and the signature.</summary>
    private const int FooterLength = 26;

    /// <summary>The byte count of the footer signature, including the terminator.</summary>
    private const int SignatureLength = FooterLength - (sizeof(uint) + sizeof(uint));

    /// <summary>The byte count of the standard extension fields.</summary>
    private const int ExtensionLength = 495;

    /// <summary>The offset of the alpha interpretation within the extension.</summary>
    private const int AlphaOffset = ExtensionLength - 1;

    /// <summary>The offset of the colour correction table pointer.</summary>
    private const int ColorCorrectionOffset = 482;

    /// <summary>The offset of the thumbnail pointer.</summary>
    private const int ThumbnailOffset = 486;

    /// <summary>The offset of the scanline table pointer.</summary>
    private const int ScanlineTableOffset = 490;

    /// <summary>The attribute field value for undefined data to be retained.</summary>
    private const byte RetainAlpha = 2;

    /// <summary>The attribute field value for meaningful straight alpha.</summary>
    private const byte UsefulAlpha = 3;

    /// <summary>The attribute field value for premultiplied alpha.</summary>
    private const byte PremultipliedAlpha = 4;

    /// <summary>Checks for the TGA 2.0 footer signature.</summary>
    /// <param name="source">The encoded image.</param>
    /// <returns>Whether the file ends in the complete signature.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source) =>
        source.Length >= FooterLength && source[^SignatureLength..].SequenceEqual("TRUEVISION-XFILE.\0"u8);

    /// <summary>Reads the footer and excludes auxiliary data from the raster.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="header">The supported image layout.</param>
    /// <returns>The available raster boundary and alpha interpretation.</returns>
    internal static TgaFooter Read(ReadOnlySpan<byte> source, in TgaHeader header)
    {
        var defaultAlpha = header.AttributeBits == 0 ? TgaAlpha.Opaque : TgaAlpha.Straight;
        if (!Matches(source))
        {
            return new(source.Length, defaultAlpha);
        }

        var footerOffset = source.Length - FooterLength;
        var footer = source[footerOffset..];
        var extension = ReadOffset(footer, header.PixelOffset, footerOffset);
        var directory = ReadOffset(footer[sizeof(uint)..], header.PixelOffset, footerOffset);
        var pixelEnd = Math.Min(extension, directory);
        return extension == footerOffset
            ? new(pixelEnd, defaultAlpha)
            : ReadExtension(source.Slice(extension, footerOffset - extension), header.PixelOffset, footerOffset, pixelEnd);
    }

    /// <summary>Reads the standard alpha and ancillary offset fields from the extension.</summary>
    /// <param name="extension">The bytes from the extension through the start of the footer.</param>
    /// <param name="pixelStart">The offset of the first encoded sample.</param>
    /// <param name="footerOffset">The offset of the file footer.</param>
    /// <param name="pixelEnd">The earliest known auxiliary data offset.</param>
    /// <returns>The raster boundary and extension alpha interpretation.</returns>
    /// <exception cref="InvalidDataException">The standard extension fields do not fit in the file.</exception>
    private static TgaFooter ReadExtension(ReadOnlySpan<byte> extension, int pixelStart, int footerOffset, int pixelEnd)
    {
        if (extension.Length < ExtensionLength)
        {
            throw new InvalidDataException("Truncated TGA extension area.");
        }

        var length = BinaryPrimitives.ReadUInt16LittleEndian(extension);
        if (length < ExtensionLength || length > extension.Length)
        {
            throw new InvalidDataException("Invalid TGA extension area length.");
        }

        pixelEnd = Math.Min(pixelEnd, ReadOffset(extension[ColorCorrectionOffset..], pixelStart, footerOffset));
        pixelEnd = Math.Min(pixelEnd, ReadOffset(extension[ThumbnailOffset..], pixelStart, footerOffset));
        pixelEnd = Math.Min(pixelEnd, ReadOffset(extension[ScanlineTableOffset..], pixelStart, footerOffset));
        var alpha = extension[AlphaOffset] switch
        {
            RetainAlpha or UsefulAlpha => TgaAlpha.Straight,
            PremultipliedAlpha => TgaAlpha.Premultiplied,
            _ => TgaAlpha.Opaque,
        };
        return new(pixelEnd, alpha);
    }

    /// <summary>Bounds a metadata offset, using the footer boundary for absent fields.</summary>
    /// <param name="field">The little-endian offset field.</param>
    /// <param name="minimum">The first possible location of the metadata.</param>
    /// <param name="maximum">The exclusive upper limit of the metadata offset.</param>
    /// <returns>The offset or the footer boundary.</returns>
    /// <exception cref="InvalidDataException">A nonzero offset is outside the metadata region.</exception>
    private static int ReadOffset(ReadOnlySpan<byte> field, int minimum, int maximum)
    {
        var offset = BinaryPrimitives.ReadUInt32LittleEndian(field);
        if (offset == 0)
        {
            return maximum;
        }

        if (offset < minimum || offset >= maximum)
        {
            throw new InvalidDataException("Invalid TGA metadata offset.");
        }

        return (int)offset;
    }
}
