// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Images.JpegXr;

/// <summary>Parses the codestream image header independently of the entropy decoder.</summary>
internal static class JpegXrHeader
{
    /// <summary>The signature length, including its terminating zero byte.</summary>
    private const int SignatureBytes = 8;

    /// <summary>The version field within the byte that follows the signature.</summary>
    private const int CodestreamVersionMask = 0xF0;

    /// <summary>The encoded version supported by this header parser.</summary>
    private const int CodestreamVersion = 0x10;

    /// <summary>The width of the byte holding the color format and depth.</summary>
    private const int HeaderFlagBits = 8;

    /// <summary>Indicates that explicit tile counts follow the stored dimensions.</summary>
    private const uint TilingFlag = 0x8000;

    /// <summary>Indicates that the packets are organized by frequency band.</summary>
    private const uint FrequencyFlag = 0x4000;

    /// <summary>The three bits encoding the default display orientation.</summary>
    private const uint OrientationMask = 0x3800;

    /// <summary>The offset of the orientation field in the header flags.</summary>
    private const int OrientationShift = 11;

    /// <summary>Indicates that an index precedes the tile packets.</summary>
    private const uint IndexFlag = 0x0400;

    /// <summary>The two bits encoding overlap between transforms.</summary>
    private const uint OverlapMask = 0x0300;

    /// <summary>Selects the compact representation of the stored dimensions.</summary>
    private const uint ShortHeaderFlag = 0x0080;

    /// <summary>Indicates that margins define a crop within the decoded grid.</summary>
    private const uint WindowingFlag = 0x0020;

    /// <summary>Indicates that the next image plane carries alpha samples.</summary>
    private const uint AlphaFlag = 0x0001;

    /// <summary>Selects the depth code in the color-format byte.</summary>
    private const uint DepthMask = 0x0F;

    /// <summary>The offset of the color format in the format byte.</summary>
    private const int ColourShift = 4;

    /// <summary>The dimension width in a compact header.</summary>
    private const int ShortDimensionBits = 16;

    /// <summary>The dimension width in an extended header.</summary>
    private const int LongDimensionBits = 32;

    /// <summary>Checks for the signature that introduces a raw JPEG XR codestream.</summary>
    /// <param name="source">The encoded image bytes.</param>
    /// <returns>Whether the bytes begin with the codestream signature.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Matches(ReadOnlySpan<byte> source) => source.StartsWith("WMPHOTO\0"u8);

    /// <summary>Creates the reader at the first flag after the codestream version byte.</summary>
    /// <param name="source">The bounded primary codestream.</param>
    /// <returns>A bit reader over the header and subsequent packets.</returns>
    /// <exception cref="InvalidDataException">The codestream does not have a complete image signature.</exception>
    /// <exception cref="NotSupportedException">The codestream version is not supported.</exception>
    internal static MostSignificantBitReader Open(ReadOnlySpan<byte> source)
    {
        if (!Matches(source) || source.Length <= SignatureBytes)
        {
            throw new InvalidDataException("The JPEG XR codestream signature is invalid or truncated.");
        }

        if ((source[SignatureBytes] & CodestreamVersionMask) != CodestreamVersion)
        {
            throw new NotSupportedException("The JPEG XR codestream version is not supported.");
        }

        return new(source[(SignatureBytes + 1)..]);
    }

    /// <summary>Reads dimensions and flags common to all versions of the supported codestream header.</summary>
    /// <param name="reader">The bits after the codestream signature and version byte.</param>
    /// <returns>The stored dimensions and coding flags.</returns>
    internal static JpegXrImageHeader Read(ref MostSignificantBitReader reader)
    {
        var flags = reader.Read(ShortDimensionBits);
        var format = reader.Read(HeaderFlagBits);
        var dimensionBits = (flags & ShortHeaderFlag) != 0 ? ShortDimensionBits : LongDimensionBits;
        var width = ReadDimension(ref reader, dimensionBits);
        var height = ReadDimension(ref reader, dimensionBits);
        var orientation = (JpegXrOrientation)((flags & OrientationMask) >> OrientationShift);
        var size = new ImageSize(width, height);
        return new(size, orientation, format >> ColourShift, format & DepthMask, flags);
    }

    /// <summary>Rejects image header features that need a different reconstruction path.</summary>
    /// <param name="header">The image-level flags and output format.</param>
    /// <exception cref="NotSupportedException">The codestream uses an unsupported reconstruction feature.</exception>
    /// <exception cref="InvalidDataException">A required tile index is missing.</exception>
    internal static void CheckDecodeFeatures(JpegXrImageHeader header)
    {
        const uint byteDepth = 1;
        const uint gray = 0;
        const uint redGreenBlue = 7;
        if (header.Depth != byteDepth || header.Colour is not (gray or redGreenBlue)
            || (header.Flags & (OverlapMask | AlphaFlag)) != 0)
        {
            throw new NotSupportedException("JPEG XR decoding supports opaque 8-bit grayscale and RGB without overlap filtering.");
        }

        if ((header.Flags & FrequencyFlag) != 0 && !HasIndex(header))
        {
            throw new InvalidDataException("A JPEG XR frequency codestream is missing its tile index.");
        }
    }

    /// <summary>Checks whether a tile table follows the image plane header.</summary>
    /// <param name="header">The flags that precede the plane header.</param>
    /// <returns>Whether the tile offsets are present.</returns>
    internal static bool HasIndex(JpegXrImageHeader header) => (header.Flags & IndexFlag) != 0;

    /// <summary>Reads a one-tile image's spatial extent, including any padding around the visible image.</summary>
    /// <param name="reader">The bits after the stored dimensions.</param>
    /// <param name="header">The dimensions and optional tiling and window flags.</param>
    /// <returns>The macroblock grid and crop offset.</returns>
    /// <exception cref="NotSupportedException">The image is split across several tiles.</exception>
    internal static JpegXrWindow ReadWindow(ref MostSignificantBitReader reader, JpegXrImageHeader header)
    {
        const int tileCountBits = 24;
        const int marginBits = 6;
        if ((header.Flags & TilingFlag) != 0 && reader.Read(tileCountBits) != 0)
        {
            throw new NotSupportedException("JPEG XR decoding does not support images split across multiple tiles.");
        }

        if ((header.Flags & WindowingFlag) == 0)
        {
            return JpegXrWindow.Default(header.Size);
        }

        var top = (int)reader.Read(marginBits);
        var left = (int)reader.Read(marginBits);
        var bottom = (int)reader.Read(marginBits);
        var right = (int)reader.Read(marginBits);
        return JpegXrWindow.Create(header.Size, left, top, right, bottom);
    }

    /// <summary>Converts a dimension-minus-one field without accepting truncation or overflow.</summary>
    /// <param name="reader">The bits at the dimension field.</param>
    /// <param name="bits">The width selected by the compact header flag.</param>
    /// <returns>The positive stored dimension in pixels.</returns>
    /// <exception cref="InvalidDataException">The field is truncated or the dimension is too large.</exception>
    private static int ReadDimension(ref MostSignificantBitReader reader, int bits)
    {
        var minusOne = reader.Read(bits);
        if (reader.IsOverrun || minusOne >= int.MaxValue)
        {
            throw new InvalidDataException("The JPEG XR image dimensions are truncated or too large.");
        }

        return (int)minusOne + 1;
    }
}
