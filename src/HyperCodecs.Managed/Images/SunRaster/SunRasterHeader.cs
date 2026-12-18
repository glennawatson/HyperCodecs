// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.SunRaster;

/// <summary>Describes a Sun rasterfile's stored scanlines.</summary>
/// <param name="Size">The image dimensions.</param>
/// <param name="Depth">The bits per source pixel.</param>
/// <param name="RowBytes">The stored bytes per row, including alignment padding.</param>
/// <param name="Encoding">The raster type field.</param>
/// <param name="MapLength">The bytes of planar colour map data.</param>
/// <param name="DataLength">The bytes of stored raster data.</param>
internal readonly record struct SunRasterHeader(ImageSize Size, int Depth, int RowBytes, int Encoding, int MapLength, int DataLength)
{
    /// <summary>The number of bytes before the colour map.</summary>
    internal const int HeaderBytes = 32;

    /// <summary>The depth of a bilevel raster.</summary>
    internal const int MonochromeDepth = 1;

    /// <summary>The depth of a nibble-indexed raster.</summary>
    internal const int NibbleDepth = 4;

    /// <summary>The depth of a byte-indexed or grayscale raster.</summary>
    internal const int ByteDepth = 8;

    /// <summary>The depth of a raster with three colour bytes per pixel.</summary>
    internal const int TrueColorDepth = 24;

    /// <summary>The depth of a raster with a spare byte before each colour triplet.</summary>
    internal const int PaddedColorDepth = 32;

    /// <summary>The type of a byte run-length encoded raster.</summary>
    internal const int ByteEncoded = 2;

    /// <summary>The type of an uncompressed raster with red stored first.</summary>
    internal const int RedGreenBlue = 3;

    /// <summary>The number of planes in an RGB colour map.</summary>
    internal const int ColorPlanes = 3;

    /// <summary>The big-endian magic number.</summary>
    private const uint Magic = 0x59A66A95;

    /// <summary>The type of a legacy uncompressed raster whose length can be zero.</summary>
    private const int Old = 0;

    /// <summary>The type of an uncompressed raster with blue stored first.</summary>
    private const int Standard = 1;

    /// <summary>The map type for a raster without a colour map.</summary>
    private const int NoMap = 0;

    /// <summary>The map type for equal-sized red, green and blue planes.</summary>
    private const int PlanarRedGreenBlue = 1;

    /// <summary>The stored row alignment in bits.</summary>
    private const int RowAlignment = 16;

    /// <summary>The offset of the stored height.</summary>
    private const int HeightOffset = 8;

    /// <summary>The offset of the pixel depth.</summary>
    private const int DepthOffset = 12;

    /// <summary>The offset of the stored raster length.</summary>
    private const int DataLengthOffset = 16;

    /// <summary>The offset of the raster type.</summary>
    private const int EncodingOffset = 20;

    /// <summary>The offset of the colour map type.</summary>
    private const int MapTypeOffset = 24;

    /// <summary>The offset of the colour map length.</summary>
    private const int MapLengthOffset = 28;

    /// <summary>Identifies the format even if the rest of the header is truncated.</summary>
    /// <param name="source">The start of the encoded file.</param>
    /// <returns>Whether the Sun rasterfile magic number is present.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source) =>
        source.Length >= sizeof(uint) && BinaryPrimitives.ReadUInt32BigEndian(source) == Magic;

    /// <summary>Validates the fixed header without reading pixels.</summary>
    /// <param name="source">The encoded file or its fixed header.</param>
    /// <param name="cancellationToken">Cancels header parsing.</param>
    /// <returns>The stored scanline layout.</returns>
    /// <exception cref="InvalidDataException">The header is malformed.</exception>
    internal static SunRasterHeader Read(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (source.Length < HeaderBytes || !Matches(source))
        {
            throw new InvalidDataException("Invalid Sun rasterfile header.");
        }

        var size = new ImageSize(ReadField(source, sizeof(uint)), ReadField(source, HeightOffset));
        _ = size.RedGreenBlueAlphaByteCount;
        var depth = ReadField(source, DepthOffset);
        var encoding = ReadField(source, EncodingOffset);
        ValidateLayout(depth, encoding);

        var mapLength = ReadField(source, MapLengthOffset);
        ValidateMap(ReadField(source, MapTypeOffset), mapLength, depth);
        var rowBytes = GetRowBytes(size.Width, depth);
        var dataLength = ValidateDataLength(ReadField(source, DataLengthOffset), rowBytes * size.Height, encoding);
        return new(size, depth, rowBytes, encoding, mapLength, dataLength);
    }

    /// <summary>Writes the eight big-endian words for a standard, unmapped BGR rasterfile.</summary>
    /// <param name="header">The fixed header to fill.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="dataLength">The total bytes in the stored scanlines, including padding.</param>
    /// <param name="cancellationToken">Cancels header writing.</param>
    internal static void WriteStandard(Span<byte> header, ImageSize size, int dataLength, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Sun Pixrect Reference Manual, section 6.2: the length excludes the header and any colour map.
        BinaryPrimitives.WriteUInt32BigEndian(header, Magic);
        BinaryPrimitives.WriteInt32BigEndian(header[sizeof(uint)..], size.Width);
        BinaryPrimitives.WriteInt32BigEndian(header[HeightOffset..], size.Height);
        BinaryPrimitives.WriteInt32BigEndian(header[DepthOffset..], TrueColorDepth);
        BinaryPrimitives.WriteInt32BigEndian(header[DataLengthOffset..], dataLength);
        BinaryPrimitives.WriteInt32BigEndian(header[EncodingOffset..], Standard);
        BinaryPrimitives.WriteInt32BigEndian(header[MapTypeOffset..], NoMap);
        BinaryPrimitives.WriteInt32BigEndian(header[MapLengthOffset..], 0);
    }

    /// <summary>Rounds a scanline up to the next 16-bit boundary.</summary>
    /// <param name="width">The validated width in pixels.</param>
    /// <param name="depth">The bits per stored pixel.</param>
    /// <returns>The stored number of bytes per scanline.</returns>
    internal static int GetRowBytes(int width, int depth) =>
        (int)(((((long)width * depth) + (RowAlignment - 1)) & -RowAlignment) / ByteDepth);

    /// <summary>Reads one big-endian header word.</summary>
    /// <param name="source">The fixed header.</param>
    /// <param name="offset">The byte offset of the word.</param>
    /// <returns>The signed value of the header word.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ReadField(ReadOnlySpan<byte> source, int offset) => BinaryPrimitives.ReadInt32BigEndian(source[offset..]);

    /// <summary>Rejects unknown raster types and pixel layouts.</summary>
    /// <param name="depth">The bits per source pixel.</param>
    /// <param name="encoding">The raster type field.</param>
    /// <exception cref="NotSupportedException">The raster type or pixel depth is not supported.</exception>
    private static void ValidateLayout(int depth, int encoding)
    {
        if (encoding is not (Old or Standard or ByteEncoded or RedGreenBlue))
        {
            throw new NotSupportedException("The Sun rasterfile type is not supported.");
        }

        if (depth is not (MonochromeDepth or NibbleDepth or ByteDepth or TrueColorDepth or PaddedColorDepth))
        {
            throw new NotSupportedException("The Sun rasterfile pixel depth is not supported.");
        }
    }

    /// <summary>Checks the map layout and number of addressable colours.</summary>
    /// <param name="mapType">The colour map type.</param>
    /// <param name="mapLength">The stored map length.</param>
    /// <param name="depth">The bits per source pixel.</param>
    /// <exception cref="NotSupportedException">The colour map type is not supported.</exception>
    /// <exception cref="InvalidDataException">The colour map has an invalid size.</exception>
    private static void ValidateMap(int mapType, int mapLength, int depth)
    {
        if (mapType is not (NoMap or PlanarRedGreenBlue))
        {
            throw new NotSupportedException("The Sun rasterfile colour map type is not supported.");
        }

        if (mapType == NoMap && mapLength != 0)
        {
            throw new InvalidDataException("The Sun rasterfile declares map bytes without a colour map.");
        }

        var maximumColors = 1 << Math.Min(depth, ByteDepth);
        if (mapLength < 0 || mapLength % ColorPlanes != 0 || mapLength / ColorPlanes > maximumColors)
        {
            throw new InvalidDataException("Invalid Sun rasterfile colour map length.");
        }
    }

    /// <summary>Gets the number of bytes to read after the colour map.</summary>
    /// <param name="storedLength">The length field in the header.</param>
    /// <param name="rawLength">The number of bytes before byte encoding.</param>
    /// <param name="encoding">The raster type field.</param>
    /// <returns>The encoded or inferred raster length.</returns>
    /// <exception cref="InvalidDataException">The raster length cannot describe the stored pixels.</exception>
    private static int ValidateDataLength(int storedLength, int rawLength, int encoding)
    {
        if (encoding == Old && storedLength == 0)
        {
            return rawLength;
        }

        if (encoding == ByteEncoded ? storedLength <= 0 : storedLength != rawLength)
        {
            throw new InvalidDataException("Invalid Sun rasterfile image data length.");
        }

        return storedLength;
    }
}
