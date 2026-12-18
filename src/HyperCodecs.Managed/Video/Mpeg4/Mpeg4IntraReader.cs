// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Video.Mpeg4;

/// <summary>Reads the macroblocks of an intra picture and the intra macroblocks of other pictures.</summary>
internal static class Mpeg4IntraReader
{
    /// <summary>The symbol of the macroblock type code that stuffs the bitstream.</summary>
    private const int IntraStuffing = 8;

    /// <summary>The first symbol of the macroblock type code that has a quantiser change.</summary>
    private const int FirstIntraWithQuantiser = 4;

    /// <summary>The number of bits of a quantiser change code.</summary>
    private const int QuantiserChangeBits = 2;

    /// <summary>The larger of the two quantiser steps.</summary>
    private const int LargeStep = 2;

    /// <summary>Gets the quantiser changes the two bit code of a macroblock selects.</summary>
    private static ReadOnlySpan<sbyte> QuantiserChanges => [-1, -LargeStep, 1, LargeStep];

    /// <summary>Reads a macroblock of an intra picture.</summary>
    /// <param name="bits">The reader at the start of the macroblock.</param>
    /// <param name="context">The picture state.</param>
    /// <exception cref="InvalidDataException">The macroblock is not valid.</exception>
    internal static void Read(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context)
    {
        int type;
        do
        {
            type = H263PictureCodes.IntraBlocks.Decode(ref bits);
            if (type < 0)
            {
                throw new InvalidDataException("An MPEG-4 intra macroblock has an invalid type code.");
            }
        }
        while (type == IntraStuffing);

        ReadRemainder(ref bits, context, type & H263PictureCodes.ChromaMask, type >= FirstIntraWithQuantiser);
    }

    /// <summary>Reads what follows the type of an intra macroblock, then the blocks.</summary>
    /// <param name="bits">The reader after the type code.</param>
    /// <param name="context">The picture state.</param>
    /// <param name="chroma">The coded block flags of the two chroma blocks.</param>
    /// <param name="hasQuantiserChange">Whether the macroblock changes the quantiser.</param>
    /// <exception cref="InvalidDataException">The macroblock is not valid.</exception>
    internal static void ReadRemainder(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context, int chroma, bool hasQuantiserChange)
    {
        var macroblock = context.Macroblock;
        macroblock.IsIntra = true;
        macroblock.PredictsCoefficients = bits.ReadBit();
        var luma = H263PictureCodes.LumaPatterns.Decode(ref bits);
        if (luma < 0)
        {
            throw new InvalidDataException("An MPEG-4 intra macroblock has an invalid block pattern.");
        }

        macroblock.CodedBlocks = (luma << H263PictureCodes.ChromaBlocks) | chroma;
        if (hasQuantiserChange)
        {
            ChangeQuantiser(ref bits, context);
        }

        macroblock.InterlacedTransform = !context.Layer.IsProgressive && bits.ReadBit();
        Mpeg4MacroblockTexture.ReadBlocks(ref bits, context);
    }

    /// <summary>Reads a quantiser change and applies it.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="context">The picture state.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void ChangeQuantiser(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context) =>
        context.SetQuantiser(context.Quantiser + QuantiserChanges[(int)bits.Read(QuantiserChangeBits)]);
}
