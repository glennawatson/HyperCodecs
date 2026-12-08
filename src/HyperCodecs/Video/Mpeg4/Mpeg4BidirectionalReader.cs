// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Video.Mpeg4;

/// <summary>Reads the macroblocks of a bidirectional picture.</summary>
internal static class Mpeg4BidirectionalReader
{
    /// <summary>The macroblock type symbol of direct prediction.</summary>
    private const int Direct = 0;

    /// <summary>The macroblock type symbol of backward prediction.</summary>
    private const int Backward = 2;

    /// <summary>The macroblock type symbol of forward prediction.</summary>
    private const int Forward = 3;

    /// <summary>The number of bits of the coded block pattern.</summary>
    private const int PatternBits = 6;

    /// <summary>The motion vector range code of the correction that direct prediction codes.</summary>
    private const int DirectRangeCode = 1;

    /// <summary>The change a quantiser change flag selects: plus or minus this.</summary>
    private const int QuantiserStep = 2;

    /// <summary>Reads a macroblock of a bidirectional picture.</summary>
    /// <param name="bits">The reader at the start of the macroblock.</param>
    /// <param name="context">The picture state.</param>
    /// <exception cref="InvalidDataException">The macroblock is not valid.</exception>
    internal static void Read(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context)
    {
        var macroblock = context.Macroblock;
        if (context.Column == 0)
        {
            Array.Clear(macroblock.LastVectors);
        }

        var anchor = context.RequiredNext;
        if (((Mpeg4MacroblockFlags)anchor.Flags[anchor.MacroblockIndex(context.Column, context.Row)] & Mpeg4MacroblockFlags.Skipped) != 0)
        {
            macroblock.IsSkipped = true;
            macroblock.UsesForward = true;
            return;
        }

        if (bits.ReadBit())
        {
            SetDirect(context, default);
            return;
        }

        ReadCoded(ref bits, context);
    }

    /// <summary>Reads a macroblock that has a coded type.</summary>
    /// <param name="bits">The reader after the first flag of the macroblock.</param>
    /// <param name="context">The picture state.</param>
    /// <exception cref="InvalidDataException">The macroblock is not valid.</exception>
    private static void ReadCoded(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context)
    {
        var macroblock = context.Macroblock;
        var hasNoPattern = bits.ReadBit();
        var type = Mpeg4Codes.BidirectionalTypes.Decode(ref bits);
        if (type < 0)
        {
            throw new InvalidDataException("An MPEG-4 bidirectional macroblock has an invalid type code.");
        }

        macroblock.CodedBlocks = hasNoPattern ? 0 : (int)bits.Read(PatternBits);
        macroblock.UsesForward = type != Backward;
        macroblock.UsesBackward = type != Forward;
        ReadModes(ref bits, context, type);
        Mpeg4MacroblockTexture.ReadBlocks(ref bits, context);
    }

    /// <summary>Reads the quantiser change, the interlacing flags and the vectors that follow the macroblock type.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="context">The picture state.</param>
    /// <param name="type">The macroblock type symbol.</param>
    /// <exception cref="InvalidDataException">The macroblock is not valid.</exception>
    private static void ReadModes(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context, int type)
    {
        var macroblock = context.Macroblock;
        var hasPattern = macroblock.CodedBlocks != 0;
        var isDirect = type == Direct;
        if (!isDirect && hasPattern && bits.ReadBit())
        {
            context.SetQuantiser(context.Quantiser + (bits.ReadBit() ? QuantiserStep : -QuantiserStep));
        }

        var progressive = context.Layer.IsProgressive;
        macroblock.InterlacedTransform = !progressive && hasPattern && bits.ReadBit();
        var isField = !progressive && !isDirect && bits.ReadBit();
        if (isField)
        {
            ReadFieldSelects(ref bits, macroblock);
        }

        ReadVectors(ref bits, context, isDirect, isField);
    }

    /// <summary>Reads the vectors of a macroblock, or the correction of a direct macroblock.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="context">The picture state.</param>
    /// <param name="isDirect">Whether the macroblock is predicted directly.</param>
    /// <param name="isField">Whether the macroblock is predicted by field.</param>
    private static void ReadVectors(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context, bool isDirect, bool isField)
    {
        if (isDirect)
        {
            var x = Mpeg4MotionVectors.ReadComponent(ref bits, 0, DirectRangeCode);
            var y = Mpeg4MotionVectors.ReadComponent(ref bits, 0, DirectRangeCode);
            SetDirect(context, new(x, y));
            return;
        }

        if (isField)
        {
            ReadFieldVectors(ref bits, context);
            return;
        }

        ReadFrameVectors(ref bits, context);
    }

    /// <summary>Applies direct prediction to the macroblock.</summary>
    /// <param name="context">The picture state.</param>
    /// <param name="correction">The coded correction to the scaled vector.</param>
    private static void SetDirect(Mpeg4PictureContext context, Mpeg4Vector correction)
    {
        var macroblock = context.Macroblock;
        macroblock.UsesForward = true;
        macroblock.UsesBackward = true;
        Mpeg4DirectVectors.Derive(context, correction.X, correction.Y);
    }

    /// <summary>Reads the reference field of each field of each direction in use.</summary>
    /// <param name="bits">The reader after the field prediction flag.</param>
    /// <param name="macroblock">The macroblock.</param>
    private static void ReadFieldSelects(scoped ref MostSignificantBitReader bits, Mpeg4Macroblock macroblock)
    {
        macroblock.PredictionType = Mpeg4PredictionType.Field;
        for (var direction = 0; direction < Mpeg4Constants.Directions; direction++)
        {
            if (!(direction == 0 ? macroblock.UsesForward : macroblock.UsesBackward))
            {
                continue;
            }

            macroblock.FieldSelect[direction * Mpeg4Constants.Fields] = (byte)bits.Read(1);
            macroblock.FieldSelect[(direction * Mpeg4Constants.Fields) + 1] = (byte)bits.Read(1);
        }
    }

    /// <summary>Reads the vector of each direction in use.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="context">The picture state.</param>
    private static void ReadFrameVectors(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context)
    {
        var macroblock = context.Macroblock;
        for (var direction = 0; direction < Mpeg4Constants.Directions; direction++)
        {
            if (!(direction == 0 ? macroblock.UsesForward : macroblock.UsesBackward))
            {
                continue;
            }

            var last = macroblock.LastVectors[direction * Mpeg4Constants.Fields];
            var code = direction == 0 ? context.Header.ForwardCode : context.Header.BackwardCode;
            var vector = new Mpeg4Vector(
                Mpeg4MotionVectors.ReadComponent(ref bits, last.X, code),
                Mpeg4MotionVectors.ReadComponent(ref bits, last.Y, code));
            macroblock.LastVectors[direction * Mpeg4Constants.Fields] = vector;
            macroblock.LastVectors[(direction * Mpeg4Constants.Fields) + 1] = vector;
            macroblock.Vectors[direction * Mpeg4Constants.VectorsPerMacroblock] = vector;
        }
    }

    /// <summary>Reads the vector of each field of each direction in use.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="context">The picture state.</param>
    private static void ReadFieldVectors(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context)
    {
        var macroblock = context.Macroblock;
        for (var direction = 0; direction < Mpeg4Constants.Directions; direction++)
        {
            if (!(direction == 0 ? macroblock.UsesForward : macroblock.UsesBackward))
            {
                continue;
            }

            var code = direction == 0 ? context.Header.ForwardCode : context.Header.BackwardCode;
            for (var field = 0; field < Mpeg4Constants.Fields; field++)
            {
                var last = macroblock.LastVectors[(direction * Mpeg4Constants.Fields) + field];
                var x = Mpeg4MotionVectors.ReadComponent(ref bits, last.X, code);
                var y = Mpeg4MotionVectors.ReadComponent(ref bits, last.Y / Mpeg4Constants.Fields, code);
                macroblock.LastVectors[(direction * Mpeg4Constants.Fields) + field] = new(x, y * Mpeg4Constants.Fields);
                macroblock.Vectors[(direction * Mpeg4Constants.VectorsPerMacroblock) + field] = new(x, y);
            }
        }
    }
}
