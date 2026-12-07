// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Fits;

/// <summary>The HCOMPRESS_1 tile header from the FITS tiled-image convention section 6.4.</summary>
/// <param name="Scale">The integer coefficient multiplier, or zero for lossless.</param>
/// <param name="ConstantCoefficient">The separately stored signed low-frequency coefficient.</param>
/// <param name="LowPlanes">The bitplanes in the low-frequency quadrant.</param>
/// <param name="EdgePlanes">The shared bitplane count of the two edge quadrants.</param>
/// <param name="DiagonalPlanes">The bitplanes in the diagonal quadrant.</param>
internal readonly record struct FitsHCompressHeader(int Scale, long ConstantCoefficient, int LowPlanes, int EdgePlanes, int DiagonalPlanes)
{
    /// <summary>The byte offset of the bitplane stream.</summary>
    internal const int Size = 25;

    /// <summary>The minimum side length for writing interoperable FITS HCOMPRESS tiles.</summary>
    internal const int MinimumSide = 4;

    /// <summary>The number of bits available for a signed coefficient's magnitude.</summary>
    private const int MagnitudeBits = 63;

    /// <summary>The start of the first axis length in the wire layout.</summary>
    private const int HeightOffset = sizeof(ushort);

    /// <summary>The start of the second axis length.</summary>
    private const int WidthOffset = HeightOffset + sizeof(int);

    /// <summary>The start of the quantization scale.</summary>
    private const int ScaleOffset = WidthOffset + sizeof(int);

    /// <summary>The start of the low-frequency coefficient.</summary>
    private const int ConstantCoefficientOffset = ScaleOffset + sizeof(int);

    /// <summary>The first of the three bitplane counts.</summary>
    private const int PlanesOffset = ConstantCoefficientOffset + sizeof(long);

    /// <summary>Checks whether an integer storage type is supported by HCOMPRESS_1.</summary>
    /// <param name="type">The FITS image sample type.</param>
    /// <returns>Whether this is a supported integer representation.</returns>
    internal static bool Supports(FitsSampleType type) => type is FitsSampleType.UnsignedByte or FitsSampleType.Int16 or FitsSampleType.Int32;

    /// <summary>Reads a complete tile header and verifies its dimensions against the FITS table.</summary>
    /// <param name="source">The compressed tile.</param>
    /// <param name="expected">The clipped tile geometry.</param>
    /// <returns>The coefficient framing.</returns>
    /// <exception cref="InvalidDataException">The tile header is missing, malformed, or inconsistent.</exception>
    internal static FitsHCompressHeader Read(ReadOnlySpan<byte> source, ImageSize expected)
    {
        if (source.Length <= Size || source[0] != 0xDD || source[1] != 0x99)
        {
            throw new InvalidDataException("The FITS HCOMPRESS tile has no valid header.");
        }

        var height = BinaryPrimitives.ReadInt32BigEndian(source[HeightOffset..]);
        var width = BinaryPrimitives.ReadInt32BigEndian(source[WidthOffset..]);
        var scale = BinaryPrimitives.ReadInt32BigEndian(source[ScaleOffset..]);
        var constantCoefficient = BinaryPrimitives.ReadInt64BigEndian(source[ConstantCoefficientOffset..]);
        var planes = source[PlanesOffset..Size];
        if (width != expected.Width || height != expected.Height || scale < 0 || planes[0] > MagnitudeBits || planes[1] > MagnitudeBits || planes[^1] > MagnitudeBits)
        {
            throw new InvalidDataException("The FITS HCOMPRESS tile dimensions, scale or bitplane counts are invalid.");
        }

        return new(scale, constantCoefficient, planes[0], planes[1], planes[^1]);
    }

    /// <summary>Writes the tile framing in big-endian order, with the slower spatial axis first.</summary>
    /// <param name="target">The room reserved for the header.</param>
    /// <param name="size">The clipped tile width and height.</param>
    internal void Write(Span<byte> target, ImageSize size)
    {
        target[0] = 0xDD;
        target[1] = 0x99;
        BinaryPrimitives.WriteInt32BigEndian(target[HeightOffset..], size.Height);
        BinaryPrimitives.WriteInt32BigEndian(target[WidthOffset..], size.Width);
        BinaryPrimitives.WriteInt32BigEndian(target[ScaleOffset..], Scale);
        BinaryPrimitives.WriteInt64BigEndian(target[ConstantCoefficientOffset..], ConstantCoefficient);
        var planes = target[PlanesOffset..Size];
        planes[0] = (byte)LowPlanes;
        planes[1] = (byte)EdgePlanes;
        planes[^1] = (byte)DiagonalPlanes;
    }
}
