// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Video.Mpeg4;

/// <summary>Reads the macroblocks of a predicted or sprite picture.</summary>
internal static class Mpeg4PredictedReader
{
    /// <summary>The symbol of the macroblock type code that stuffs the bitstream.</summary>
    private const int Stuffing = 20;

    /// <summary>The group of the macroblock types that have a quantiser change but no intra coding.</summary>
    private const int InterWithQuantiserGroup = 1;

    /// <summary>The group of the macroblock type with a vector for each luminance block.</summary>
    private const int FourVectorsGroup = 2;

    /// <summary>The group of the first intra macroblock type.</summary>
    private const int IntraGroup = 3;

    /// <summary>The group of the intra macroblock type with a quantiser change.</summary>
    private const int IntraWithQuantiserGroup = 4;

    /// <summary>The number of bits a macroblock type symbol uses for its chroma pattern.</summary>
    private const int GroupShift = 2;

    /// <summary>The value returned by <see cref="ReadType"/> for a macroblock that is not coded.</summary>
    private const int NotCoded = -1;

    /// <summary>Reads a macroblock of a predicted or sprite picture.</summary>
    /// <param name="bits">The reader at the start of the macroblock.</param>
    /// <param name="context">The picture state.</param>
    /// <exception cref="InvalidDataException">The macroblock is not valid.</exception>
    internal static void Read(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context)
    {
        var type = ReadType(ref bits);
        if (type == NotCoded)
        {
            ReadSkipped(context);
            return;
        }

        var group = type >> GroupShift;
        var chroma = type & H263PictureCodes.ChromaMask;
        if (group < IntraGroup)
        {
            ReadInter(ref bits, context, chroma, group);
            return;
        }

        Mpeg4IntraReader.ReadRemainder(ref bits, context, chroma, group == IntraWithQuantiserGroup);
    }

    /// <summary>Reads the not coded flag and the macroblock type, skipping stuffing.</summary>
    /// <param name="bits">The reader at the start of the macroblock.</param>
    /// <returns>The macroblock type symbol, or <see cref="NotCoded"/> when the macroblock is skipped.</returns>
    /// <exception cref="InvalidDataException">The type code is not valid.</exception>
    private static int ReadType(scoped ref MostSignificantBitReader bits)
    {
        while (true)
        {
            if (bits.ReadBit())
            {
                return NotCoded;
            }

            var type = H263PictureCodes.PredictedBlocks.Decode(ref bits);
            if (type is < 0 or > Stuffing)
            {
                throw new InvalidDataException("An MPEG-4 predicted macroblock has an invalid type code.");
            }

            if (type != Stuffing)
            {
                return type;
            }
        }
    }

    /// <summary>Sets the macroblock that is not coded, which repeats the reference or follows the global motion.</summary>
    /// <param name="context">The picture state.</param>
    private static void ReadSkipped(Mpeg4PictureContext context)
    {
        var macroblock = context.Macroblock;
        macroblock.IsSkipped = true;
        macroblock.UsesForward = true;
        if (!context.UsesGlobalMotion)
        {
            return;
        }

        macroblock.PredictionType = Mpeg4PredictionType.GlobalMotion;
        macroblock.Vectors[0] = GlobalVector(context);
    }

    /// <summary>Reads an inter macroblock.</summary>
    /// <param name="bits">The reader after the macroblock type.</param>
    /// <param name="context">The picture state.</param>
    /// <param name="chroma">The coded block flags of the two chroma blocks.</param>
    /// <param name="group">The group of the macroblock type.</param>
    /// <exception cref="InvalidDataException">The macroblock is not valid.</exception>
    private static void ReadInter(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context, int chroma, int group)
    {
        var macroblock = context.Macroblock;
        var hasFourVectors = group == FourVectorsGroup;
        var usesGlobal = !hasFourVectors && context.UsesGlobalMotion && bits.ReadBit();
        var luma = H263PictureCodes.LumaPatterns.Decode(ref bits);
        if (luma < 0)
        {
            throw new InvalidDataException("An MPEG-4 predicted macroblock has an invalid block pattern.");
        }

        macroblock.CodedBlocks = ((H263PictureCodes.LumaMask - luma) << H263PictureCodes.ChromaBlocks) | chroma;
        if (group == InterWithQuantiserGroup)
        {
            Mpeg4IntraReader.ChangeQuantiser(ref bits, context);
        }

        macroblock.InterlacedTransform = !context.Layer.IsProgressive && macroblock.CodedBlocks != 0 && bits.ReadBit();
        macroblock.UsesForward = true;
        ReadMotion(ref bits, context, hasFourVectors, usesGlobal);
        Mpeg4MacroblockTexture.ReadBlocks(ref bits, context);
    }

    /// <summary>Reads the motion of an inter macroblock: four vectors, global motion, two field vectors or one vector.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="context">The picture state.</param>
    /// <param name="hasFourVectors">Whether the macroblock has a vector for each luminance block.</param>
    /// <param name="usesGlobal">Whether the macroblock follows the global motion.</param>
    private static void ReadMotion(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context, bool hasFourVectors, bool usesGlobal)
    {
        if (hasFourVectors)
        {
            ReadFourVectors(ref bits, context);
            return;
        }

        if (usesGlobal)
        {
            context.Macroblock.PredictionType = Mpeg4PredictionType.GlobalMotion;
            context.Macroblock.Vectors[0] = GlobalVector(context);
            return;
        }

        if (!context.Layer.IsProgressive && bits.ReadBit())
        {
            ReadFieldVectors(ref bits, context);
            return;
        }

        ReadFrameVector(ref bits, context);
    }

    /// <summary>Gets the vector global motion gives the macroblock.</summary>
    /// <param name="context">The picture state.</param>
    /// <returns>The vector.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Mpeg4Vector GlobalVector(Mpeg4PictureContext context) =>
        Mpeg4SpriteVectors.Compute(context.Global.Sprite, context.Column, context.Row, context.Header.ForwardCode, context.Layer.QuarterPixel);

    /// <summary>Reads the single vector of a macroblock.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="context">The picture state.</param>
    private static void ReadFrameVector(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context)
    {
        var predicted = Mpeg4MotionVectors.Predict(context.Current, context.Column, context.Row, 0, context.Packet);
        var code = context.Header.ForwardCode;
        var x = Mpeg4MotionVectors.ReadComponent(ref bits, predicted.X, code);
        var y = Mpeg4MotionVectors.ReadComponent(ref bits, predicted.Y, code);
        context.Macroblock.Vectors[0] = new(x, y);
    }

    /// <summary>Reads the vectors of the two fields of a macroblock.</summary>
    /// <param name="bits">The reader after the field prediction flag.</param>
    /// <param name="context">The picture state.</param>
    private static void ReadFieldVectors(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context)
    {
        var macroblock = context.Macroblock;
        macroblock.PredictionType = Mpeg4PredictionType.Field;
        macroblock.FieldSelect[0] = (byte)bits.Read(1);
        macroblock.FieldSelect[1] = (byte)bits.Read(1);
        var predicted = Mpeg4MotionVectors.Predict(context.Current, context.Column, context.Row, 0, context.Packet);
        var code = context.Header.ForwardCode;
        for (var field = 0; field < Mpeg4Constants.Fields; field++)
        {
            var x = Mpeg4MotionVectors.ReadComponent(ref bits, predicted.X, code);
            var y = Mpeg4MotionVectors.ReadComponent(ref bits, predicted.Y / Mpeg4Constants.Fields, code);
            macroblock.Vectors[field] = new(x, y);
        }
    }

    /// <summary>Reads the four vectors of a macroblock that has one for each luminance block.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="context">The picture state.</param>
    private static void ReadFourVectors(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context)
    {
        var macroblock = context.Macroblock;
        macroblock.PredictionType = Mpeg4PredictionType.FourVectors;
        var code = context.Header.ForwardCode;
        for (var block = 0; block < Mpeg4Constants.LuminanceBlocks; block++)
        {
            var predicted = Mpeg4MotionVectors.Predict(context.Current, context.Column, context.Row, block, context.Packet);
            var x = Mpeg4MotionVectors.ReadComponent(ref bits, predicted.X, code);
            var y = Mpeg4MotionVectors.ReadComponent(ref bits, predicted.Y, code);
            macroblock.Vectors[block] = new(x, y);

            // Later blocks of the macroblock predict from this one.
            Mpeg4MacroblockOutput.StoreBlock(context, block, macroblock.Vectors[block]);
        }
    }
}
