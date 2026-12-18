// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using HyperCodecs.Bits;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Video.Mpeg4;

/// <summary>Reads the video object layer header of ISO/IEC 14496-2 section 6.2.3 for rectangular Simple and Advanced Simple Profile streams.</summary>
internal static class Mpeg4LayerReader
{
    /// <summary>The video object type of the Simple Profile.</summary>
    internal const int SimpleObjectType = 1;

    /// <summary>The video object type of the Advanced Simple Profile.</summary>
    internal const int AdvancedSimpleObjectType = 0x11;

    /// <summary>The largest picture area the decoder allocates buffers for.</summary>
    internal const int MaximumPixels = 0x1000 * 0x1000;

    /// <summary>The video object type of the Simple Studio Profile.</summary>
    private const int SimpleStudioObjectType = 0x0E;

    /// <summary>The video object type of the Core Studio Profile.</summary>
    private const int CoreStudioObjectType = 0x0F;

    /// <summary>The bits of the video object type indication.</summary>
    private const int ObjectTypeBits = 8;

    /// <summary>The bits of the object layer version.</summary>
    private const int VersionBits = 4;

    /// <summary>The bits of the object layer priority.</summary>
    private const int PriorityBits = 3;

    /// <summary>The bits of the pixel aspect ratio code.</summary>
    private const int AspectBits = 4;

    /// <summary>The aspect ratio code that is followed by an explicit ratio.</summary>
    private const int ExtendedAspect = 0x0F;

    /// <summary>The bits of an explicit pixel aspect ratio.</summary>
    private const int ExtendedAspectBits = 16;

    /// <summary>The bits of the chroma format that precede the low delay flag.</summary>
    private const int ChromaFormatBits = 2;

    /// <summary>The bits of the variable buffer verifier parameters, markers included.</summary>
    private const int BufferParameterBits = 79;

    /// <summary>The bits of the shape.</summary>
    private const int ShapeBits = 2;

    /// <summary>The shape code of a rectangular layer.</summary>
    private const int RectangularShape = 0;

    /// <summary>The bits of the time increment resolution.</summary>
    private const int ResolutionBits = 16;

    /// <summary>The bits of the width and height fields.</summary>
    private const int ExtentBits = 13;

    /// <summary>The sprite usage code of a static sprite.</summary>
    private const int StaticSprite = 1;

    /// <summary>The sprite usage code of global motion compensation.</summary>
    private const int GlobalMotionSprite = 2;

    /// <summary>The bits of the sprite usage in version 2 and later layers.</summary>
    private const int SpriteUsageBits = 2;

    /// <summary>The bits of the number of warping points.</summary>
    private const int WarpPointBits = 6;

    /// <summary>The most warping points a sprite codes.</summary>
    private const int MaximumWarpPoints = 3;

    /// <summary>The bits of the sprite warping accuracy.</summary>
    private const int AccuracyBits = 2;

    /// <summary>The bits of the quantiser precision and the bits per pixel.</summary>
    private const int PrecisionBits = 4;

    /// <summary>The quantiser precision of 8 bit video.</summary>
    private const int StandardQuantiserBits = 5;

    /// <summary>The fewest quantiser bits the standard allows.</summary>
    private const int FewestQuantiserBits = 3;

    /// <summary>The most quantiser bits the standard allows.</summary>
    private const int MostQuantiserBits = 9;

    /// <summary>The bits per pixel of 8 bit video.</summary>
    private const int EightBitDepth = 8;

    /// <summary>The bits of a quantisation matrix entry.</summary>
    private const int MatrixEntryBits = 8;

    /// <summary>Reads a video object layer header, starting after its start code.</summary>
    /// <param name="bits">The reader on the first byte after the start code.</param>
    /// <returns>The layer parameters.</returns>
    /// <exception cref="InvalidDataException">The header is truncated or holds invalid values.</exception>
    /// <exception cref="NotSupportedException">The layer uses a shape, a sprite, scalability or a profile outside Simple and Advanced Simple.</exception>
    internal static Mpeg4VideoObjectLayer Read(scoped ref MostSignificantBitReader bits)
    {
        bits.Skip(1);
        var objectType = (int)bits.Read(ObjectTypeBits);
        if (objectType is SimpleStudioObjectType or CoreStudioObjectType)
        {
            throw new NotSupportedException("MPEG-4 studio profile layers are not supported.");
        }

        var version = bits.ReadBit() ? ReadIdentifier(ref bits) : 1;
        if (bits.Read(AspectBits) == ExtendedAspect)
        {
            bits.Skip(ExtendedAspectBits);
        }

        var hasControl = bits.ReadBit();
        var lowDelay = hasControl ? ReadControlParameters(ref bits) : objectType is SimpleObjectType or AdvancedSimpleObjectType;
        if (bits.Read(ShapeBits) != RectangularShape)
        {
            throw new NotSupportedException("MPEG-4 binary and grayscale shapes belong to the Core profile.");
        }

        bits.Skip(1);
        var resolution = (int)bits.Read(ResolutionBits);
        bits.Skip(1);
        if (bits.ReadBit())
        {
            bits.Skip(TimeIncrementBits(resolution));
        }

        var layer = ReadPictureParameters(ref bits, version, resolution) with { ObjectType = objectType, LowDelay = lowDelay, HasControlParameters = hasControl };
        return Validate(layer, ref bits);
    }

    /// <summary>Reads the version and priority of an identified layer.</summary>
    /// <param name="bits">The reader.</param>
    /// <returns>The version.</returns>
    private static int ReadIdentifier(scoped ref MostSignificantBitReader bits)
    {
        var version = (int)bits.Read(VersionBits);
        bits.Skip(PriorityBits);
        return version;
    }

    /// <summary>Reads the control parameters and returns the low delay flag.</summary>
    /// <param name="bits">The reader.</param>
    /// <returns>The low delay flag.</returns>
    private static bool ReadControlParameters(scoped ref MostSignificantBitReader bits)
    {
        bits.Skip(ChromaFormatBits);
        var lowDelay = bits.ReadBit();
        if (bits.ReadBit())
        {
            Mpeg4Bits.Skip(ref bits, BufferParameterBits);
        }

        return lowDelay;
    }

    /// <summary>Gets the bits of a picture's time increment.</summary>
    /// <param name="resolution">The time increment resolution.</param>
    /// <returns>The bit count, at least 1.</returns>
    private static int TimeIncrementBits(int resolution) => BitOperations.Log2((uint)Math.Max(resolution - 1, 1)) + 1;

    /// <summary>Reads the fields that follow the time base.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="version">The object layer version.</param>
    /// <param name="resolution">The time increment resolution.</param>
    /// <returns>The layer, still without its object type and low delay flag.</returns>
    /// <exception cref="NotSupportedException">The layer uses a sprite, scalability or a tool outside Simple and Advanced Simple.</exception>
    private static Mpeg4VideoObjectLayer ReadPictureParameters(scoped ref MostSignificantBitReader bits, int version, int resolution)
    {
        bits.Skip(1);
        var width = (int)bits.Read(ExtentBits);
        bits.Skip(1);
        var height = (int)bits.Read(ExtentBits);
        bits.Skip(1);
        var progressive = !bits.ReadBit();
        bits.Skip(1);
        var sprite = ReadSprite(ref bits, version);
        var quantiserBits = ReadQuantiserBits(ref bits);
        var matrices = ReadMatrices(ref bits);
        var quarterPixel = version != 1 && bits.ReadBit();
        var complexity = Mpeg4ComplexityReader.Read(ref bits);
        var resyncDisabled = bits.ReadBit();
        var partitioned = bits.ReadBit();
        var reversible = partitioned && bits.ReadBit();
        if (version != 1)
        {
            SkipVersionTwoTools(ref bits);
        }

        if (bits.ReadBit())
        {
            throw new NotSupportedException("MPEG-4 scalability is not part of the Simple or Advanced Simple profile.");
        }

        return new(
            0,
            width,
            height,
            resolution,
            TimeIncrementBits(resolution),
            progressive,
            quarterPixel,
            sprite,
            matrices.Intra,
            matrices.Inter,
            resyncDisabled,
            partitioned,
            reversible,
            false,
            false,
            quantiserBits,
            complexity);
    }

    /// <summary>Reads the sprite usage fields.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="version">The object layer version.</param>
    /// <returns>The global motion compensation settings.</returns>
    /// <exception cref="NotSupportedException">The layer uses a static sprite.</exception>
    /// <exception cref="InvalidDataException">The sprite has more than three warping points.</exception>
    private static Mpeg4SpriteSettings ReadSprite(scoped ref MostSignificantBitReader bits, int version)
    {
        var usage = version == 1 ? (int)bits.Read(1) : (int)bits.Read(SpriteUsageBits);
        if (usage == StaticSprite)
        {
            throw new NotSupportedException("MPEG-4 static sprites are not part of the Simple or Advanced Simple profile.");
        }

        if (usage != GlobalMotionSprite)
        {
            return default;
        }

        var points = (int)bits.Read(WarpPointBits);
        var accuracy = (int)bits.Read(AccuracyBits);
        return points <= MaximumWarpPoints
            ? new(true, points, accuracy, bits.ReadBit())
            : throw new InvalidDataException("An MPEG-4 sprite has more than three warping points.");
    }

    /// <summary>Reads the quantiser precision fields.</summary>
    /// <param name="bits">The reader.</param>
    /// <returns>The number of bits of the picture quantiser.</returns>
    /// <exception cref="NotSupportedException">The layer is not 8 bit video.</exception>
    private static int ReadQuantiserBits(scoped ref MostSignificantBitReader bits)
    {
        if (!bits.ReadBit())
        {
            return StandardQuantiserBits;
        }

        var quantiserBits = (int)bits.Read(PrecisionBits);
        if (bits.Read(PrecisionBits) != EightBitDepth || quantiserBits is < FewestQuantiserBits or > MostQuantiserBits)
        {
            throw new NotSupportedException("MPEG-4 video deeper than 8 bits is not part of the Simple or Advanced Simple profile.");
        }

        return quantiserBits;
    }

    /// <summary>Reads the quantisation type and any custom matrices.</summary>
    /// <param name="bits">The reader.</param>
    /// <returns>The intra and inter matrices in raster order, both empty for H.263 quantisation.</returns>
    /// <exception cref="InvalidDataException">A custom matrix starts with a zero entry.</exception>
    private static Mpeg4Matrices ReadMatrices(scoped ref MostSignificantBitReader bits)
    {
        if (!bits.ReadBit())
        {
            return new([], []);
        }

        var intra = Mpeg4QuantiserTables.DefaultIntraMatrix.ToArray();
        var inter = Mpeg4QuantiserTables.DefaultInterMatrix.ToArray();
        if (bits.ReadBit())
        {
            ReadMatrix(ref bits, intra);
        }

        if (bits.ReadBit())
        {
            ReadMatrix(ref bits, inter);
        }

        return new(intra, inter);
    }

    /// <summary>Reads a custom quantisation matrix, which ends early with a zero and then repeats its last entry.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="matrix">The matrix to fill, in raster order.</param>
    /// <exception cref="InvalidDataException">The matrix starts with a zero entry.</exception>
    private static void ReadMatrix(scoped ref MostSignificantBitReader bits, Span<byte> matrix)
    {
        var scan = JpegDiscreteCosineTransformOrder.Zigzag;
        byte last = 0;
        var ended = false;
        for (var index = 0; index < matrix.Length; index++)
        {
            if (!ended)
            {
                var value = (byte)bits.Read(MatrixEntryBits);
                ended = value == 0;
                last = ended ? last : value;
            }

            matrix[scan[index]] = last;
        }

        if (last == 0)
        {
            throw new InvalidDataException("An MPEG-4 quantisation matrix starts with a zero entry.");
        }
    }

    /// <summary>Skips the new prediction and reduced resolution fields of version 2 layers.</summary>
    /// <param name="bits">The reader.</param>
    /// <exception cref="NotSupportedException">The layer enables a tool outside Simple and Advanced Simple.</exception>
    private static void SkipVersionTwoTools(scoped ref MostSignificantBitReader bits)
    {
        if (bits.ReadBit())
        {
            throw new NotSupportedException("MPEG-4 new prediction is not part of the Simple or Advanced Simple profile.");
        }

        if (bits.ReadBit())
        {
            throw new NotSupportedException("MPEG-4 reduced resolution pictures are not part of the Simple or Advanced Simple profile.");
        }
    }

    /// <summary>Checks the parsed layer against the reader and the supported picture sizes.</summary>
    /// <param name="layer">The parsed layer.</param>
    /// <param name="bits">The reader, which reports whether the header ran past its data.</param>
    /// <returns>The layer.</returns>
    /// <exception cref="InvalidDataException">The header is truncated or the size or time resolution is not usable.</exception>
    private static Mpeg4VideoObjectLayer Validate(Mpeg4VideoObjectLayer layer, scoped ref MostSignificantBitReader bits)
    {
        if (bits.IsOverrun)
        {
            throw new InvalidDataException("The MPEG-4 video object layer header is truncated.");
        }

        if (layer.Width == 0 || layer.Height == 0 || layer.TimeResolution == 0 || (long)layer.Width * layer.Height > MaximumPixels)
        {
            throw new InvalidDataException("The MPEG-4 video object layer has an invalid size or time resolution.");
        }

        return layer;
    }
}
