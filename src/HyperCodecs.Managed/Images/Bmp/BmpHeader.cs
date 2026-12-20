// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Bmp;

/// <summary>Describes the pixel format and storage order of a DIB.</summary>
/// <param name="Size">The image dimensions.</param>
/// <param name="HeaderLength">The declared DIB header size.</param>
/// <param name="BitsPerPixel">The number of stored bits in each pixel.</param>
/// <param name="Compression">The encoding of the pixel array.</param>
/// <param name="TopDown">Whether the first stored row is the top row.</param>
internal readonly record struct BmpHeader(ImageSize Size, int HeaderLength, int BitsPerPixel, BmpCompression Compression, bool TopDown)
{
    /// <summary>The size of a BITMAPCOREHEADER.</summary>
    internal const int CoreLength = 12;

    /// <summary>The size of a BITMAPINFOHEADER.</summary>
    internal const int InformationLength = 40;

    /// <summary>The size of a BITMAPV2INFOHEADER.</summary>
    internal const int V2Length = 52;

    /// <summary>The size of a BITMAPV3INFOHEADER.</summary>
    internal const int V3Length = 56;

    /// <summary>The size of a BITMAPV4HEADER.</summary>
    internal const int V4Length = 108;

    /// <summary>The size of a BITMAPV5HEADER.</summary>
    internal const int V5Length = 124;

    /// <summary>The pixel depth of a monochrome bitmap.</summary>
    internal const int MonochromeDepth = 1;

    /// <summary>The pixel depth of a nibble-indexed bitmap.</summary>
    internal const int NibbleDepth = 4;

    /// <summary>The pixel depth of a byte-indexed bitmap.</summary>
    internal const int IndexDepth = 8;

    /// <summary>The pixel depth of a 16-bit direct-colour bitmap.</summary>
    internal const int WordDepth = 16;

    /// <summary>The pixel depth of a 24-bit direct-colour bitmap.</summary>
    internal const int BlueGreenRedDepth = 24;

    /// <summary>The pixel depth of a 32-bit direct-colour bitmap.</summary>
    internal const int DoubleWordDepth = 32;

    /// <summary>The offset of the height in the core header.</summary>
    private const int CoreHeightField = 6;

    /// <summary>The offset of the plane count in the core header.</summary>
    private const int CorePlanesField = 8;

    /// <summary>The offset of the pixel depth in the core header.</summary>
    private const int CoreDepthField = 10;

    /// <summary>The offset of the height in the information header.</summary>
    private const int HeightField = 8;

    /// <summary>The offset of the plane count in the information header.</summary>
    private const int PlanesField = 12;

    /// <summary>The offset of the pixel depth in the information header.</summary>
    private const int DepthField = 14;

    /// <summary>The offset of the compression code in the information header.</summary>
    private const int CompressionField = 16;

    /// <summary>Gets the storage length of a palette entry.</summary>
    internal int PaletteStride => HeaderLength == CoreLength ? BlueGreenRedDepth / IndexDepth : sizeof(uint);

    /// <summary>Reads the Windows core, info or extended header.</summary>
    /// <param name="source">The DIB header and optional payload.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The bitmap format.</returns>
    /// <exception cref="InvalidDataException">The bitmap information header is missing or damaged.</exception>
    internal static BmpHeader Read(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (source.Length < sizeof(uint))
        {
            throw new InvalidDataException("The BMP information header is missing.");
        }

        var length = BinaryPrimitives.ReadUInt32LittleEndian(source);
        ValidateLength(length, source.Length);
        return length == CoreLength ? ReadCore(source) : ReadInformation(source, (int)length);
    }

    /// <summary>Checks whether the bitmap uses a palette to describe pixels.</summary>
    /// <param name="header">The bitmap format.</param>
    /// <returns>Whether pixels refer to colour table entries.</returns>
    internal static bool IsIndexed(BmpHeader header) => header.BitsPerPixel is MonochromeDepth or NibbleDepth or IndexDepth;

    /// <summary>Checks the header size before accessing any fields.</summary>
    /// <param name="length">The declared header size.</param>
    /// <param name="available">The length of the input.</param>
    /// <exception cref="InvalidDataException">The input does not contain the full header.</exception>
    /// <exception cref="NotSupportedException">The header version is unknown.</exception>
    private static void ValidateLength(uint length, int available)
    {
        if (length > available)
        {
            throw new InvalidDataException("The BMP information header is truncated.");
        }

        if (length is not (CoreLength or InformationLength or V2Length or V3Length or V4Length or V5Length))
        {
            throw new NotSupportedException("Unrecognised BMP information header version.");
        }
    }

    /// <summary>Reads a bottom-up core bitmap with 16-bit dimensions.</summary>
    /// <param name="source">The core header bytes.</param>
    /// <returns>The bitmap format.</returns>
    /// <exception cref="InvalidDataException">The core bitmap is not a recognised pixel format.</exception>
    private static BmpHeader ReadCore(ReadOnlySpan<byte> source)
    {
        var width = BinaryPrimitives.ReadUInt16LittleEndian(source[sizeof(uint)..]);
        var height = BinaryPrimitives.ReadUInt16LittleEndian(source[CoreHeightField..]);
        var depth = BinaryPrimitives.ReadUInt16LittleEndian(source[CoreDepthField..]);
        ValidatePlanesAndSize(BinaryPrimitives.ReadUInt16LittleEndian(source[CorePlanesField..]), width, height);
        if (depth is not (MonochromeDepth or NibbleDepth or IndexDepth or BlueGreenRedDepth))
        {
            throw new InvalidDataException("The core BMP pixel depth is invalid.");
        }

        return new(new(width, height), CoreLength, depth, BmpCompression.RedGreenBlue, TopDown: false);
    }

    /// <summary>Reads an information header with 32-bit dimensions.</summary>
    /// <param name="source">The information header bytes.</param>
    /// <param name="length">The declared header size.</param>
    /// <returns>The bitmap format.</returns>
    private static BmpHeader ReadInformation(ReadOnlySpan<byte> source, int length)
    {
        var width = BinaryPrimitives.ReadInt32LittleEndian(source[sizeof(uint)..]);
        var height = BinaryPrimitives.ReadInt32LittleEndian(source[HeightField..]);
        ValidatePlanesAndSize(BinaryPrimitives.ReadUInt16LittleEndian(source[PlanesField..]), width, height);

        var compression = (BmpCompression)BinaryPrimitives.ReadUInt32LittleEndian(source[CompressionField..]);
        var depth = BinaryPrimitives.ReadUInt16LittleEndian(source[DepthField..]);
        var topDown = height < 0;
        ValidateFormat(compression, depth, topDown);
        return new(new(width, Math.Abs(height)), length, depth, compression, topDown);
    }

    /// <summary>Rejects invalid plane counts and dimensions.</summary>
    /// <param name="planes">The number of planes.</param>
    /// <param name="width">The signed pixel width.</param>
    /// <param name="height">The signed pixel height.</param>
    /// <exception cref="InvalidDataException">The dimensions or the number of planes are invalid.</exception>
    private static void ValidatePlanesAndSize(int planes, int width, int height)
    {
        if (planes != 1 || width <= 0 || height is 0 or int.MinValue)
        {
            throw new InvalidDataException("The BMP dimensions or plane count are invalid.");
        }
    }

    /// <summary>Checks the header's compression, depth and storage order combination.</summary>
    /// <param name="compression">The compression code.</param>
    /// <param name="depth">The pixel depth.</param>
    /// <param name="topDown">Whether the DIB uses top-down storage.</param>
    /// <exception cref="InvalidDataException">The bit depth or storage order conflicts with the compression method.</exception>
    /// <exception cref="NotSupportedException">The compression method is unknown.</exception>
    private static void ValidateFormat(BmpCompression compression, int depth, bool topDown)
    {
        if (compression > BmpCompression.AlphaBitFields)
        {
            throw new NotSupportedException("Unrecognised BMP compression method.");
        }

        if (!HasValidDepth(compression, depth) || (topDown && compression is not (BmpCompression.RedGreenBlue or BmpCompression.BitFields or BmpCompression.AlphaBitFields)))
        {
            throw new InvalidDataException("The BMP pixel depth or storage order does not match its compression method.");
        }
    }

    /// <summary>Checks the allowed pixel depths for each compression method.</summary>
    /// <param name="compression">The compression code.</param>
    /// <param name="depth">The pixel depth.</param>
    /// <returns>Whether the depth is valid for the compression method.</returns>
    private static bool HasValidDepth(BmpCompression compression, int depth)
    {
        if (compression == BmpCompression.RedGreenBlue)
        {
            return IsRedGreenBlueDepth(depth);
        }

        if (compression == BmpCompression.RunLength8)
        {
            return depth == IndexDepth;
        }

        if (compression == BmpCompression.RunLength4)
        {
            return depth == NibbleDepth;
        }

        return compression is BmpCompression.BitFields or BmpCompression.AlphaBitFields
            ? depth is WordDepth or DoubleWordDepth
            : depth == 0;
    }

    /// <summary>Checks the valid pixel depths of an uncompressed bitmap.</summary>
    /// <param name="depth">The pixel depth.</param>
    /// <returns>Whether the pixel layout is supported.</returns>
    private static bool IsRedGreenBlueDepth(int depth) => depth is MonochromeDepth or NibbleDepth or IndexDepth or WordDepth or BlueGreenRedDepth or DoubleWordDepth;
}
