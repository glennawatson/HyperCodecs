// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Video.Mpeg4;

/// <summary>Reads the video object plane header of ISO/IEC 14496-2 section 6.2.5.</summary>
internal static class Mpeg4PlaneReader
{
    /// <summary>The bits of the coding type.</summary>
    private const int TypeBits = 2;

    /// <summary>The bits of the intra constant coefficient threshold code.</summary>
    private const int ThresholdBits = 3;

    /// <summary>The bits of a motion vector range code.</summary>
    private const int RangeCodeBits = 3;

    /// <summary>The longest run of ones the modulo time base may hold before the plane is rejected.</summary>
    private const int MaximumModuloTimeBase = 1 << 16;

    /// <summary>Reads a plane header, starting after the start code.</summary>
    /// <param name="bits">The reader on the first byte after the start code.</param>
    /// <param name="layer">The layer the plane belongs to.</param>
    /// <returns>The plane header; a plane that is not coded has only its type and time.</returns>
    /// <exception cref="InvalidDataException">The header is truncated or holds invalid values.</exception>
    /// <exception cref="NotSupportedException">The sprite codes a brightness change.</exception>
    internal static Mpeg4PlaneHeader Read(scoped ref MostSignificantBitReader bits, Mpeg4VideoObjectLayer layer)
    {
        var type = (Mpeg4PictureType)bits.Read(TypeBits);
        var moduloTimeBase = 0;
        while (bits.ReadBit() && !bits.IsOverrun)
        {
            moduloTimeBase = Math.Min(moduloTimeBase + 1, MaximumModuloTimeBase);
        }

        bits.Skip(1);
        var timeIncrement = (int)bits.Read(layer.TimeIncrementBits);
        bits.Skip(1);
        var header = new Mpeg4PlaneHeader(type, moduloTimeBase, timeIncrement, bits.ReadBit(), false, 0, false, false, default, 0, 1, 1);
        if (bits.IsOverrun)
        {
            throw new InvalidDataException("The MPEG-4 video object plane header is truncated.");
        }

        return header.IsCoded ? ReadCoded(ref bits, layer, header) : header;
    }

    /// <summary>Reads the warping point displacements of a sprite picture.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="sprite">The sprite settings of the layer.</param>
    /// <returns>The displacements.</returns>
    /// <exception cref="InvalidDataException">A displacement has an invalid length code.</exception>
    /// <exception cref="NotSupportedException">The sprite codes a brightness change.</exception>
    internal static Mpeg4WarpPoints ReadWarpPoints(scoped ref MostSignificantBitReader bits, Mpeg4SpriteSettings sprite)
    {
        if (sprite.BrightnessChange)
        {
            throw new NotSupportedException("MPEG-4 sprite brightness change is not part of the Advanced Simple profile.");
        }

        var points = new Mpeg4WarpPoints(0, 0, 0, 0, 0, 0);
        for (var index = 0; index < sprite.WarpPoints; index++)
        {
            var x = ReadDisplacement(ref bits);
            var y = ReadDisplacement(ref bits);
            points = index switch
            {
                0 => points with { FirstX = x, FirstY = y },
                1 => points with { SecondX = x, SecondY = y },
                _ => points with { ThirdX = x, ThirdY = y },
            };
        }

        return points;
    }

    /// <summary>Reads the fields of a plane that has macroblock data.</summary>
    /// <param name="bits">The reader after the coded flag.</param>
    /// <param name="layer">The layer.</param>
    /// <param name="header">The header with its type and time.</param>
    /// <returns>The complete header.</returns>
    /// <exception cref="InvalidDataException">The header is truncated or holds an invalid quantiser or range code.</exception>
    /// <exception cref="NotSupportedException">The sprite codes a brightness change.</exception>
    private static Mpeg4PlaneHeader ReadCoded(scoped ref MostSignificantBitReader bits, Mpeg4VideoObjectLayer layer, in Mpeg4PlaneHeader header)
    {
        var usesGlobalMotion = header.Type == Mpeg4PictureType.Sprite && layer.Sprite.UsesGlobalMotion;
        var noRounding = (header.Type == Mpeg4PictureType.Predictive || usesGlobalMotion) && bits.ReadBit();
        SkipComplexity(ref bits, layer.Complexity, header.Type);
        var threshold = Mpeg4QuantiserTables.ConstantCoefficientThresholds[(int)bits.Read(ThresholdBits)];
        var topFieldFirst = !layer.IsProgressive && bits.ReadBit();
        var alternateScan = !layer.IsProgressive && bits.ReadBit();
        var warp = usesGlobalMotion ? ReadWarpPoints(ref bits, layer.Sprite) : default;
        return ReadQuantiserAndRanges(
            ref bits,
            layer,
            header with
            {
                NoRounding = noRounding,
                ConstantCoefficientThreshold = threshold,
                TopFieldFirst = topFieldFirst,
                AlternateVerticalScan = alternateScan,
                Warp = warp,
            });
    }

    /// <summary>Reads the quantiser and the motion vector range codes that end the header.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="layer">The layer.</param>
    /// <param name="header">The header read so far.</param>
    /// <returns>The complete header.</returns>
    /// <exception cref="InvalidDataException">The header is truncated or holds an invalid quantiser or range code.</exception>
    private static Mpeg4PlaneHeader ReadQuantiserAndRanges(scoped ref MostSignificantBitReader bits, Mpeg4VideoObjectLayer layer, in Mpeg4PlaneHeader header)
    {
        var quantiser = (int)bits.Read(layer.QuantiserBits);
        var forward = header.Type == Mpeg4PictureType.Intra ? 1 : (int)bits.Read(RangeCodeBits);
        var backward = header.Type == Mpeg4PictureType.Bidirectional ? (int)bits.Read(RangeCodeBits) : 1;
        if (bits.IsOverrun || quantiser == 0 || forward == 0 || backward == 0)
        {
            throw new InvalidDataException("The MPEG-4 video object plane header is truncated or holds an invalid quantiser or range code.");
        }

        return header with
        {
            Quantiser = Math.Min(quantiser, Mpeg4QuantiserTables.MaximumQuantiser),
            ForwardCode = forward,
            BackwardCode = backward,
        };
    }

    /// <summary>Skips the complexity estimates that a picture of a type carries.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="complexity">The bits each kind of picture carries.</param>
    /// <param name="type">The coding type.</param>
    private static void SkipComplexity(scoped ref MostSignificantBitReader bits, in Mpeg4ComplexityBits complexity, Mpeg4PictureType type)
    {
        Mpeg4Bits.Skip(ref bits, complexity.Intra);
        Mpeg4Bits.Skip(ref bits, type == Mpeg4PictureType.Intra ? 0 : complexity.Predicted);
        Mpeg4Bits.Skip(ref bits, type == Mpeg4PictureType.Bidirectional ? complexity.Bidirectional : 0);
    }

    /// <summary>Reads one displacement and the marker bit after it.</summary>
    /// <param name="bits">The reader.</param>
    /// <returns>The signed displacement.</returns>
    /// <exception cref="InvalidDataException">The length code is invalid.</exception>
    private static int ReadDisplacement(scoped ref MostSignificantBitReader bits)
    {
        var length = Mpeg4Codes.SpriteLengths.Decode(ref bits);
        if (length == PrefixCodeTable.Invalid)
        {
            throw new InvalidDataException("An MPEG-4 sprite displacement has an invalid length code.");
        }

        var value = length > 0 ? Mpeg4Bits.ReadFolded(ref bits, length) : 0;
        bits.Skip(1);
        return value;
    }
}
