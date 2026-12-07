// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Video.H263;

/// <summary>The coding mode and block flags of one macroblock.</summary>
/// <param name="Mode">The decoded mode, including skipped and stuffing markers.</param>
/// <param name="BlockMask">Six bits identifying blocks with nonzero coded coefficients.</param>
internal readonly record struct H263Macroblock(H263MacroblockMode Mode, int BlockMask)
{
    /// <summary>The stuffing entry in the intra macroblock table.</summary>
    private const int IntraStuffing = 8;

    /// <summary>The stuffing entry in the predicted macroblock table.</summary>
    private const int PredictedStuffing = 20;

    /// <summary>Gets whether this macroblock has no motion or residual data.</summary>
    internal bool IsSkipped => Mode == H263MacroblockMode.Skipped;

    /// <summary>Gets whether every transform block is independently coded.</summary>
    internal bool IsIntra => Mode is H263MacroblockMode.Intra or H263MacroblockMode.IntraWithQuantizer;

    /// <summary>Gets whether each luma block has a distinct transmitted motion vector.</summary>
    internal bool HasFourVectors => Mode is H263MacroblockMode.InterWithFourVectors or H263MacroblockMode.InterWithFourVectorsAndQuantizer;

    /// <summary>Gets the optional coefficient predictor shared by the six intra blocks.</summary>
    internal H263IntraPrediction IntraPrediction { get; init; }

    /// <summary>Reads the mode, coded block pattern, and any change in quantizer.</summary>
    /// <param name="bits">The reader at the start of the macroblock.</param>
    /// <param name="predictive">Whether the picture permits inter prediction.</param>
    /// <param name="options">The optional prediction, transform and quantizer modes.</param>
    /// <param name="quantizer">The running group quantizer, updated if this macroblock carries a delta.</param>
    /// <returns>The macroblock, a skip marker, or a stuffing marker.</returns>
    /// <exception cref="InvalidDataException">The codeword is truncated or forbidden by the picture options.</exception>
    internal static H263Macroblock Read(scoped ref MsbBitReader bits, bool predictive, in H263ExtendedOptions options, ref int quantizer)
    {
        if (predictive && bits.ReadBit())
        {
            return new(H263MacroblockMode.Skipped, 0);
        }

        var chromaCode = ReadCode(ref bits, predictive ? H263PictureCodes.PredictedBlocks : H263PictureCodes.IntraBlocks);
        if (chromaCode == (predictive ? PredictedStuffing : IntraStuffing))
        {
            return new(H263MacroblockMode.Stuffing, 0);
        }

        var mode = ReadMode(chromaCode, predictive, options);
        var chromaPattern = (mode == H263MacroblockMode.InterWithFourVectorsAndQuantizer ? chromaCode - H263PictureCodes.FourVectorsWithQuantizerOffset : chromaCode)
            & H263PictureCodes.ChromaMask;
        return ReadBlocks(ref bits, mode, chromaPattern, options, ref quantizer);
    }

    /// <summary>Reads the prediction, coded block flags and quantizer change.</summary>
    /// <param name="bits">The reader immediately after MCBPC.</param>
    /// <param name="mode">The decoded macroblock type.</param>
    /// <param name="chromaPattern">The coded chroma block flags.</param>
    /// <param name="options">The DC and AC coding modes and quantizer syntax.</param>
    /// <param name="quantizer">The running group quantizer.</param>
    /// <returns>The macroblock with its transform flags.</returns>
    private static H263Macroblock ReadBlocks(
        scoped ref MsbBitReader bits,
        H263MacroblockMode mode,
        int chromaPattern,
        in H263ExtendedOptions options,
        ref int quantizer)
    {
        var intra = mode is H263MacroblockMode.Intra or H263MacroblockMode.IntraWithQuantizer;
        var prediction = intra && options.UsesAdvancedIntra ? H263AdvancedIntraCodes.ReadPrediction(ref bits) : H263IntraPrediction.Disabled;
        var lumaCode = ReadCode(ref bits, H263PictureCodes.LumaPatterns);
        var luma = intra || (options.UsesAlternativeInterCodes && chromaPattern == H263PictureCodes.ChromaMask) ? lumaCode : H263PictureCodes.LumaMask - lumaCode;
        if (mode is H263MacroblockMode.InterWithQuantizer or H263MacroblockMode.IntraWithQuantizer or H263MacroblockMode.InterWithFourVectorsAndQuantizer)
        {
            quantizer = ReadQuantizerChange(ref bits, quantizer, options.UsesModifiedQuantization);
        }

        return new(mode, (luma << H263PictureCodes.ChromaBlocks) | chromaPattern) { IntraPrediction = prediction };
    }

    /// <summary>Reads one code from the picture's variable-length tables.</summary>
    /// <param name="bits">The reader at the head of the code.</param>
    /// <param name="table">The table for the current syntax field.</param>
    /// <returns>The index in the relevant H.263 table.</returns>
    /// <exception cref="InvalidDataException">The code is invalid or truncated.</exception>
    private static int ReadCode(scoped ref MsbBitReader bits, PrefixCodeTable table)
    {
        var code = table.Decode(ref bits);
        return code != PrefixCodeTable.Invalid && !bits.IsOverrun ? code : throw new InvalidDataException("Invalid H.263 macroblock codeword.");
    }

    /// <summary>Maps the chroma code to the signalled macroblock mode.</summary>
    /// <param name="code">The decoded index in Table 7 or 8.</param>
    /// <param name="predictive">Whether the picture permits inter prediction.</param>
    /// <param name="options">The optional motion modes and picture header kind.</param>
    /// <returns>The macroblock mode.</returns>
    /// <exception cref="InvalidDataException">The mode needs an optional extension.</exception>
    private static H263MacroblockMode ReadMode(int code, bool predictive, in H263ExtendedOptions options)
    {
        if (predictive && code >= H263PictureCodes.FourVectorsWithQuantizerOffset)
        {
            return options.AllowsFourVectors && options.MotionMode >= H263MotionMode.ExtendedBounded
                ? H263MacroblockMode.InterWithFourVectorsAndQuantizer
                : throw new InvalidDataException("H.263 four-vector macroblocks with a quantizer update require an extended header with advanced prediction or deblocking enabled.");
        }

        var mode = (code >> H263PictureCodes.ChromaBlocks) + (predictive ? 0 : (int)H263MacroblockMode.Intra);
        return mode switch
        {
            (int)H263MacroblockMode.Inter => H263MacroblockMode.Inter,
            (int)H263MacroblockMode.InterWithQuantizer => H263MacroblockMode.InterWithQuantizer,
            (int)H263MacroblockMode.InterWithFourVectors when options.AllowsFourVectors => H263MacroblockMode.InterWithFourVectors,
            (int)H263MacroblockMode.Intra => H263MacroblockMode.Intra,
            (int)H263MacroblockMode.IntraWithQuantizer => H263MacroblockMode.IntraWithQuantizer,
            _ => throw new InvalidDataException("The H.263 baseline picture uses an extended macroblock mode."),
        };
    }

    /// <summary>Applies the change in quantizer from Table 13 or Annex T.</summary>
    /// <param name="bits">The reader at the quantizer update.</param>
    /// <param name="quantizer">The running luma quantizer.</param>
    /// <param name="modifiedQuantization">Whether the update uses Annex T.</param>
    /// <returns>The new quantizer.</returns>
    private static int ReadQuantizerChange(scoped ref MsbBitReader bits, int quantizer, bool modifiedQuantization)
    {
        if (modifiedQuantization)
        {
            return H263ModifiedQuantization.ReadChange(ref bits, quantizer);
        }

        const int DeltaBits = 2;
        ReadOnlySpan<sbyte> deltas = [-1, -2, 1, 2];
        return Math.Clamp(quantizer + deltas[(int)bits.Read(DeltaBits)], 1, H263GroupHeader.MaximumQuantizer);
    }
}
