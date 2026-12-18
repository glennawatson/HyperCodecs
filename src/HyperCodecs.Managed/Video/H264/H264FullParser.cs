// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Reads the macroblock layer: the type, the prediction, the coded block pattern, the quantiser change and the residual (clause 7.3.5 of ITU-T H.264).</summary>
internal static class H264FullParser
{
    /// <summary>The count two: a double weight, a doubling step, or a shift or distance of two.</summary>
    private const int Twice = 2;

    /// <summary>The mb_type of an I macroblock whose samples are coded as they are.</summary>
    private const int PulseCodeModulationType = 25;

    /// <summary>The number of intra macroblock types of Intra16x16 macroblocks that are a multiple of the number of prediction modes.</summary>
    private const int ModesPerBlockType = 4;

    /// <summary>The number of chroma coded block pattern values.</summary>
    private const int ChromaPatternValues = 3;

    /// <summary>The first Intra16x16 type that codes the luma blocks.</summary>
    private const int FirstCodedLuma16x16 = 13;

    /// <summary>The first mb_type of intra macroblocks in a P slice.</summary>
    private const int PredictedIntraOffset = 5;

    /// <summary>The coded block pattern of an I_PCM macroblock as neighbours see it: all luma blocks and chroma with detail levels.</summary>
    private const int PulseCodeModulationPattern = 0x2F;

    /// <summary>The count of quantiser values.</summary>
    private const int QuantiserRange = 52;

    /// <summary>The luma part of the coded block pattern.</summary>
    private const int LumaMask = 0xF;

    /// <summary>The shift of the chroma part of the coded block pattern.</summary>
    private const int ChromaShift = 4;

    /// <summary>The type that marks a macroblock as an SI macroblock.</summary>
    private const int SwitchingType = -2;

    /// <summary>The type that marks a macroblock as an inter macroblock.</summary>
    private const int InterType = -1;

    /// <summary>Reads a macroblock that is not skipped and decodes its syntax. The caller reconstructs it afterwards.</summary>
    /// <param name="slice">The slice. Its macroblock has its position, neighbours and field flag set.</param>
    internal static void Parse(H264FullSlice slice)
    {
        var macroblock = slice.Macroblock;
        var picture = slice.Picture;
        macroblock.Reset();
        macroblock.Quantiser = slice.Quantiser;
        var type = slice.Entropy.ReadMacroblockType(slice);
        macroblock.RawType = type;
        var intraType = IntraTypeOf(slice, type);
        if (intraType == InterType)
        {
            ParseInter(slice, type);
        }
        else if (intraType == PulseCodeModulationType)
        {
            ParsePulseCodeModulation(slice);
            return;
        }
        else
        {
            ParseIntra(slice, intraType);
        }

        if (macroblock.CodedBlockPatternLuma != 0 || macroblock.CodedBlockPatternChroma != 0 || macroblock.Kind == H264FullKind.Intra16x16)
        {
            ReadQuantiser(slice);
            macroblock.Bypass = slice.SequenceParameterSet.TransformBypass && slice.Quantiser + slice.SequenceParameterSet.QuantiserBitDepthOffsetLuma == 0;
            H264FullResidualParser.Parse(slice);
        }
        else
        {
            slice.PreviousQuantiserChanged = false;
            macroblock.Bypass = slice.SequenceParameterSet.TransformBypass && slice.Quantiser + slice.SequenceParameterSet.QuantiserBitDepthOffsetLuma == 0;
        }

        macroblock.Quantiser = slice.Quantiser;
        picture.Quantiser[macroblock.Address] = (sbyte)slice.Quantiser;
        picture.Bypass[macroblock.Address] = macroblock.Bypass;
    }

    /// <summary>Works out which intra macroblock type a macroblock type number stands for.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="type">The macroblock type number of the slice type.</param>
    /// <returns>The intra type from 0 to 25, <see cref="InterType"/> or <see cref="SwitchingType"/>.</returns>
    /// <exception cref="InvalidDataException">The type is not valid.</exception>
    private static int IntraTypeOf(H264FullSlice slice, int type)
    {
        int intra;
        switch (slice.Header.SliceType)
        {
            case H264SliceHeader.I:
                {
                    intra = type;
                    break;
                }

            case H264SliceHeader.SwitchingIntra:
                {
                    intra = type == 0 ? SwitchingType : type - 1;
                    break;
                }

            case H264SliceHeader.B:
                {
                    intra = type >= H264BTypes.IntraOffset ? type - H264BTypes.IntraOffset : InterType;
                    break;
                }

            default:
                {
                    intra = type >= PredictedIntraOffset ? type - PredictedIntraOffset : InterType;
                    break;
                }
        }

        if (intra > PulseCodeModulationType)
        {
            throw new InvalidDataException("An H.264 macroblock type is not valid.");
        }

        return intra;
    }

    /// <summary>Reads an I_PCM macroblock.</summary>
    /// <param name="slice">The slice.</param>
    private static void ParsePulseCodeModulation(H264FullSlice slice)
    {
        var macroblock = slice.Macroblock;
        var picture = slice.Picture;
        macroblock.Kind = H264FullKind.PulseCodeModulation;
        picture.Kind[macroblock.Address] = H264FullKind.PulseCodeModulation;
        picture.CodedBlockPattern[macroblock.Address] = PulseCodeModulationPattern;
        picture.Quantiser[macroblock.Address] = 0;
        macroblock.Quantiser = 0;
        slice.PreviousQuantiserChanged = false;
        slice.Entropy.ReadPulseCodeModulationSamples(slice);
    }

    /// <summary>Reads the prediction part and the coded block pattern of an intra macroblock.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="intraType">The intra type from 0 to 24, or <see cref="SwitchingType"/>.</param>
    private static void ParseIntra(H264FullSlice slice, int intraType)
    {
        var macroblock = slice.Macroblock;
        var picture = slice.Picture;
        if (intraType >= 1)
        {
            var index = intraType - 1;
            macroblock.Kind = H264FullKind.Intra16x16;
            macroblock.Intra16x16Mode = index % ModesPerBlockType;
            macroblock.CodedBlockPatternChroma = slice.ChromaArrayType is 1 or Twice ? (index / ModesPerBlockType) % ChromaPatternValues : 0;
            macroblock.CodedBlockPatternLuma = intraType >= FirstCodedLuma16x16 ? LumaMask : 0;
            picture.Kind[macroblock.Address] = H264FullKind.Intra16x16;
            ReadChromaMode(slice);
            StorePattern(slice);
            return;
        }

        var eight = intraType == 0 && slice.PictureParameterSet.Transform8x8 && slice.Entropy.ReadTransform8x8Flag(slice);
        macroblock.Kind = BlockKind(intraType, eight);
        macroblock.Transform8x8 = eight;
        picture.Kind[macroblock.Address] = macroblock.Kind;
        picture.Transform8x8[macroblock.Address] = eight;
        H264FullIntraParser.ReadModes(slice, eight);
        ReadChromaMode(slice);
        ReadPattern(slice, true);
    }

    /// <summary>Gets the kind of a macroblock that is predicted block by block.</summary>
    /// <param name="intraType">The intra type.</param>
    /// <param name="eight">Whether the blocks are 8x8.</param>
    /// <returns>The kind.</returns>
    private static H264FullKind BlockKind(int intraType, bool eight)
    {
        if (intraType == SwitchingType)
        {
            return H264FullKind.SwitchingIntra;
        }

        return eight ? H264FullKind.Intra8x8 : H264FullKind.Intra4x4;
    }

    /// <summary>Reads intra_chroma_pred_mode when the macroblock has subsampled chroma.</summary>
    /// <param name="slice">The slice.</param>
    private static void ReadChromaMode(H264FullSlice slice)
    {
        if (slice.ChromaArrayType is not (1 or Twice))
        {
            return;
        }

        var mode = slice.Entropy.ReadIntraChromaMode(slice);
        slice.Macroblock.ChromaMode = mode;
        slice.Picture.ChromaPredictionMode[slice.Macroblock.Address] = (byte)mode;
    }

    /// <summary>Reads the coded block pattern and stores it.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="isIntra">Whether the macroblock is intra coded.</param>
    /// <exception cref="InvalidDataException">The pattern is not valid.</exception>
    private static void ReadPattern(H264FullSlice slice, bool isIntra)
    {
        var pattern = slice.Entropy.ReadCodedBlockPattern(slice, isIntra);
        if (pattern < 0)
        {
            throw new InvalidDataException("An H.264 coded block pattern is not valid.");
        }

        slice.Macroblock.CodedBlockPatternLuma = pattern & LumaMask;
        slice.Macroblock.CodedBlockPatternChroma = pattern >> ChromaShift;
        StorePattern(slice);
    }

    /// <summary>Stores the coded block pattern of the macroblock for its neighbours.</summary>
    /// <param name="slice">The slice.</param>
    private static void StorePattern(H264FullSlice slice)
    {
        var macroblock = slice.Macroblock;
        slice.Picture.CodedBlockPattern[macroblock.Address] = (byte)(macroblock.CodedBlockPatternLuma | (macroblock.CodedBlockPatternChroma << ChromaShift));
    }

    /// <summary>Reads the prediction part and the coded block pattern of an inter macroblock.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="type">The inter macroblock type number.</param>
    private static void ParseInter(H264FullSlice slice, int type)
    {
        var macroblock = slice.Macroblock;
        var picture = slice.Picture;
        macroblock.Kind = H264FullKind.Inter;
        picture.Kind[macroblock.Address] = H264FullKind.Inter;
        var wholeBlocks = H264FullInterParser.Parse(slice, type);
        picture.Kind[macroblock.Address] = macroblock.Kind;
        ReadPattern(slice, false);
        if (macroblock.CodedBlockPatternLuma == 0 || !slice.PictureParameterSet.Transform8x8 || !wholeBlocks)
        {
            return;
        }

        var eight = slice.Entropy.ReadTransform8x8Flag(slice);
        macroblock.Transform8x8 = eight;
        picture.Transform8x8[macroblock.Address] = eight;
    }

    /// <summary>Reads mb_qp_delta and applies it to the quantiser of the slice.</summary>
    /// <param name="slice">The slice.</param>
    /// <exception cref="InvalidDataException">The change is not valid.</exception>
    private static void ReadQuantiser(H264FullSlice slice)
    {
        var offset = slice.SequenceParameterSet.QuantiserBitDepthOffsetLuma;
        var delta = slice.Entropy.ReadQuantiserDelta(slice);
        var limit = (QuantiserRange >> 1) + (offset >> 1);
        if (delta < -limit || delta >= limit)
        {
            throw new InvalidDataException("An H.264 quantiser change is not valid.");
        }

        slice.PreviousQuantiserChanged = delta != 0;
        slice.Quantiser = ((slice.Quantiser + delta + QuantiserRange + (Twice * offset)) % (QuantiserRange + offset)) - offset;
    }
}
