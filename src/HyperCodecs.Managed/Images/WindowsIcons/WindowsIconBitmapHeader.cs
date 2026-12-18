// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.WindowsIcons;

/// <summary>The DIB header of an ICO or CUR frame.</summary>
/// <param name="HeaderLength">The length declared by the DIB header.</param>
/// <param name="TopDown">Whether the scanlines begin at the top of the image.</param>
/// <param name="Depth">The number of bits per color pixel.</param>
/// <param name="Compression">The DIB compression field.</param>
internal readonly record struct WindowsIconBitmapHeader(int HeaderLength, bool TopDown, int Depth, uint Compression)
{
    /// <summary>BI_RGB, representing an uncompressed bitmap with implicit channels.</summary>
    internal const uint RedGreenBlue = 0;

    /// <summary>BI_BITFIELDS, representing an uncompressed bitmap with explicit channel masks.</summary>
    internal const uint Bitfields = 3;

    /// <summary>BI_ALPHABITFIELDS, representing explicit RGB and alpha masks.</summary>
    internal const uint AlphaBitfields = 6;

    /// <summary>The DIB header with no channel masks built into it.</summary>
    internal const int InformationLength = 40;

    /// <summary>The DIB header with RGB masks built into it.</summary>
    internal const int V2Length = 52;

    /// <summary>The smallest DIB header with an alpha mask built into it.</summary>
    internal const int V3Length = 56;

    /// <summary>The DIB depth for a monochrome bitmap.</summary>
    internal const int MonochromeDepth = 1;

    /// <summary>The DIB depth for 16-color bitmaps.</summary>
    internal const int NibbleDepth = 4;

    /// <summary>The DIB depth for 256-color bitmaps.</summary>
    internal const int IndexedDepth = 8;

    /// <summary>The DIB depth for bitmaps with two bytes per color pixel.</summary>
    internal const int WordDepth = 16;

    /// <summary>The DIB depth for bitmaps with three bytes per color pixel.</summary>
    internal const int BlueGreenRedDepth = 24;

    /// <summary>The DIB depth for bitmaps with four bytes per color pixel.</summary>
    internal const int BlueGreenRedAlphaDepth = 32;

    /// <summary>Reads the header and checks the complete frame dimensions against the directory.</summary>
    /// <param name="source">The DIB payload.</param>
    /// <param name="size">The visible dimensions from the enclosing directory.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The validated header.</returns>
    /// <exception cref="InvalidDataException">The dimensions or plane count disagree with the directory.</exception>
    internal static WindowsIconBitmapHeader Read(ReadOnlySpan<byte> source, ImageSize size, CancellationToken cancellationToken)
    {
        const int WidthOffset = sizeof(uint);
        const int HeightOffset = 8;
        const int PlanesOffset = 12;
        const int DepthOffset = 14;
        const int CompressionOffset = 16;
        const int PlanesPerFrame = 2;
        cancellationToken.ThrowIfCancellationRequested();
        var headerLength = ReadLength(source);
        var width = BinaryPrimitives.ReadInt32LittleEndian(source[WidthOffset..]);
        var height = BinaryPrimitives.ReadInt32LittleEndian(source[HeightOffset..]);
        var planes = BinaryPrimitives.ReadUInt16LittleEndian(source[PlanesOffset..]);
        var doubledHeight = size.Height * PlanesPerFrame;
        if (width != size.Width || (height != doubledHeight && height != -doubledHeight) || planes != 1)
        {
            throw new InvalidDataException("The Windows bitmap dimensions or plane count do not agree with the directory.");
        }

        var depth = BinaryPrimitives.ReadUInt16LittleEndian(source[DepthOffset..]);
        var compression = BinaryPrimitives.ReadUInt32LittleEndian(source[CompressionOffset..]);
        ValidateEncoding(depth, compression);
        return new(headerLength, height < 0, depth, compression);
    }

    /// <summary>Checks that the declared header extent fits within the payload.</summary>
    /// <param name="source">The DIB payload.</param>
    /// <returns>The header length.</returns>
    /// <exception cref="InvalidDataException">The header is truncated or the header type is unsupported.</exception>
    private static int ReadLength(ReadOnlySpan<byte> source)
    {
        const int V4Length = 108;
        const int V5Length = 124;
        if (source.Length < InformationLength)
        {
            throw new InvalidDataException("The Windows image bitmap header is truncated.");
        }

        var length = BinaryPrimitives.ReadInt32LittleEndian(source);
        if (length is not (InformationLength or V2Length or V3Length or V4Length or V5Length) || length > source.Length)
        {
            throw new InvalidDataException("The Windows image bitmap header length is invalid or unsupported.");
        }

        return length;
    }

    /// <summary>Checks the color depth and compression combinations supported by Windows icons and cursors.</summary>
    /// <param name="depth">The DIB bit depth.</param>
    /// <param name="compression">The DIB compression field.</param>
    /// <exception cref="InvalidDataException">The depth and compression pair is unsupported.</exception>
    private static void ValidateEncoding(int depth, uint compression)
    {
        ReadOnlySpan<int> plainDepths = [MonochromeDepth, NibbleDepth, IndexedDepth, WordDepth, BlueGreenRedDepth, BlueGreenRedAlphaDepth];
        ReadOnlySpan<int> maskedDepths = [WordDepth, BlueGreenRedAlphaDepth];
        ReadOnlySpan<uint> maskedCompressions = [Bitfields, AlphaBitfields];
        var valid = compression == RedGreenBlue ? plainDepths.Contains(depth) : maskedCompressions.Contains(compression) && maskedDepths.Contains(depth);

        if (!valid)
        {
            throw new InvalidDataException("The Windows image bitmap bit depth or compression is unsupported.");
        }
    }
}
