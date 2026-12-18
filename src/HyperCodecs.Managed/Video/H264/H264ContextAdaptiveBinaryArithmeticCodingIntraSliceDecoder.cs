// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.H264;

/// <summary>Reads the macroblocks of intra slices coded with CABAC and has them reconstructed.</summary>
[DebuggerDisplay("H264CabacIntraSliceDecoder")]
internal sealed class H264ContextAdaptiveBinaryArithmeticCodingIntraSliceDecoder : IH264ContextAdaptiveBinaryArithmeticCodingMacroblocks
{
    /// <summary>The first context of mb_type for I slices.</summary>
    private const int MacroblockTypeBase = 3;

    /// <summary>The context of the bin that says whether a luma coefficient is coded in an Intra 16x16 macroblock.</summary>
    private const int MacroblockTypeLuma = 6;

    /// <summary>The context of the bin that says whether chroma coefficients are coded.</summary>
    private const int MacroblockTypeChroma = 7;

    /// <summary>The context of the bin that says whether chroma AC coefficients are coded.</summary>
    private const int MacroblockTypeChromaDetail = 8;

    /// <summary>The context of the first bin of the Intra 16x16 prediction mode.</summary>
    private const int MacroblockTypeModeHigh = 9;

    /// <summary>The context of the second bin of the Intra 16x16 prediction mode.</summary>
    private const int MacroblockTypeModeLow = 10;

    /// <summary>The context offset of the chroma bins of mb_type for an intra macroblock in a P or B slice.</summary>
    private const int InterIntraChroma = 2;

    /// <summary>The context offset of the prediction mode bins of mb_type for an intra macroblock in a P or B slice.</summary>
    private const int InterIntraMode = 3;

    /// <summary>The first context of transform_size_8x8_flag.</summary>
    private const int Transform8x8Context = 399;

    /// <summary>The coefficients of an 8x8 block.</summary>
    private const int LargeBlock = 64;

    /// <summary>The context of prev_intra4x4_pred_mode_flag.</summary>
    private const int PreviousIntraModeContext = 68;

    /// <summary>The context of the bins of rem_intra4x4_pred_mode.</summary>
    private const int RemainingIntraModeContext = 69;

    /// <summary>The first context of intra_chroma_pred_mode.</summary>
    private const int ChromaModeBase = 64;

    /// <summary>The context of the bins of intra_chroma_pred_mode after the first.</summary>
    private const int ChromaModeLater = 67;

    /// <summary>The first context of the luma bins of coded_block_pattern.</summary>
    private const int CodedBlockPatternLumaBase = 73;

    /// <summary>The first context of the chroma bins of coded_block_pattern.</summary>
    private const int CodedBlockPatternChromaBase = 77;

    /// <summary>The first context of mb_qp_delta.</summary>
    private const int QuantiserDeltaBase = 60;

    /// <summary>The context of the second bin of mb_qp_delta.</summary>
    private const int QuantiserDeltaSecond = 62;

    /// <summary>The context of the later bins of mb_qp_delta.</summary>
    private const int QuantiserDeltaLater = 63;

    /// <summary>The most bins a valid mb_qp_delta has.</summary>
    private const int MaxQuantiserDeltaBinaryDecisions = 104;

    /// <summary>The Intra 16x16 mb_types that share a chroma pattern.</summary>
    private const int ModesPerGroup = 4;

    /// <summary>The Intra 16x16 mb_types that have the same luma flag.</summary>
    private const int TypesPerLumaFlag = 12;

    /// <summary>The luma blocks in an 8x8 group, which share a bit of the coded block pattern.</summary>
    private const int BlocksPerGroup = 4;

    /// <summary>The 8x8 groups in a macroblock.</summary>
    private const int Groups = 4;

    /// <summary>The coefficients of an Intra 16x16 DC block or of a luma block.</summary>
    private const int FullBlock = 16;

    /// <summary>The coefficients of a chroma DC block.</summary>
    private const int ChromaAverageCoefficients = 4;

    /// <summary>The coded block pattern chroma value that has AC coefficients.</summary>
    private const int ChromaWithDetail = 2;

    /// <summary>The largest chroma prediction mode.</summary>
    private const int MaxChromaMode = 3;

    /// <summary>The shift of the chroma value in a stored coded block pattern.</summary>
    private const int CodedBlockPatternChromaShift = 4;

    /// <summary>The bits of rem_intra4x4_pred_mode.</summary>
    private const int RemainingModeBits = 3;

    /// <summary>Makes the samples of the macroblocks.</summary>
    private readonly H264IntraReconstructor _reconstructor = new();

    /// <summary>The picture being decoded.</summary>
    private H264Picture? _picture;

    /// <summary>The picture parameter set.</summary>
    private H264PictureParameterSet? _pictureParameterSet;

    /// <summary>The number of the slice being decoded.</summary>
    private int _slice;

    /// <summary>The macroblock being decoded.</summary>
    private H264CurrentMacroblock? _macroblock;

    /// <summary>The state of each context.</summary>
    private byte[]? _contexts;

    /// <summary>The luma quantiser of the macroblock before.</summary>
    private int _quantizer;

    /// <summary>Gets the luma quantiser of the macroblock before.</summary>
    internal int Quantiser => _quantizer;

    /// <summary>Gets or sets a value indicating whether the macroblock before had a mb_qp_delta other than zero.</summary>
    internal bool PreviousHadQuantiserDelta { get; set; }

    /// <summary>Gets the state of each context.</summary>
    private byte[] Contexts => RequiredState.Value(_contexts);

    /// <summary>Gets the macroblock being decoded.</summary>
    private H264CurrentMacroblock Macroblock => RequiredState.Value(_macroblock);

    /// <summary>Gets the picture parameter set.</summary>
    private H264PictureParameterSet PictureParameterSet => RequiredState.Value(_pictureParameterSet);

    /// <summary>Gets the picture being decoded.</summary>
    private H264Picture Picture => RequiredState.Value(_picture);

    /// <summary>Points the decoder at an I slice, so one object serves every slice of a worker.</summary>
    /// <param name="picture">The picture to decode into.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="scale">The level scale factors.</param>
    /// <param name="slice">The number of the slice.</param>
    /// <param name="startingQuantizer">The quantiser the slice starts from.</param>
    /// <param name="work">The decoder's working memory.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Bind(H264Picture picture, H264PictureParameterSet pictureParameterSet, H264LevelScale scale, int slice, int startingQuantizer, H264SliceWork work) =>
        Bind(picture, pictureParameterSet, scale, slice, startingQuantizer, work.Macroblock, work.Contexts);

    /// <summary>Points the decoder at a slice that shares its macroblock and contexts with the decoder of a P or B slice.</summary>
    /// <param name="picture">The picture to decode into.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="scale">The level scale factors.</param>
    /// <param name="slice">The number of the slice.</param>
    /// <param name="startingQuantizer">The quantiser the slice starts from.</param>
    /// <param name="macroblock">The macroblock being decoded.</param>
    /// <param name="contexts">The state of each context.</param>
    internal void Bind(H264Picture picture, H264PictureParameterSet pictureParameterSet, H264LevelScale scale, int slice, int startingQuantizer, H264CurrentMacroblock macroblock, byte[] contexts)
    {
        _picture = picture;
        _pictureParameterSet = pictureParameterSet;
        _reconstructor.Bind(picture, pictureParameterSet, scale);
        _slice = slice;
        _quantizer = startingQuantizer;
        _macroblock = macroblock;
        _contexts = contexts;
        PreviousHadQuantiserDelta = false;
    }

    /// <summary>Decodes the macroblocks of a slice.</summary>
    /// <param name="rawByteSequencePayload">The payload of the slice's NAL unit.</param>
    /// <param name="dataBit">The bit index where the slice data starts (before the alignment bits).</param>
    /// <param name="firstMacroblock">The address of the slice's first macroblock.</param>
    /// <exception cref="InvalidDataException">The slice data is damaged.</exception>
    /// <exception cref="NotSupportedException">The slice uses a feature this decoder does not read.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Decode(ReadOnlySpan<byte> rawByteSequencePayload, long dataBit, int firstMacroblock) =>
        H264ContextAdaptiveBinaryArithmeticCodingSliceLoop.Run(this, Picture, new(Contexts, true, 0, _quantizer), rawByteSequencePayload, dataBit, firstMacroblock);

    /// <summary>Reads and reconstructs an intra macroblock of a P or B slice, after the slice's mb_type prefix said the macroblock is intra.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="rawByteSequencePayload">The slice's payload, for macroblocks of raw samples.</param>
    /// <param name="address">The macroblock's address.</param>
    /// <param name="baseContext">The first context of the rest of mb_type: 17 in a P slice, 32 in a B slice.</param>
    internal void DecodeIntraInInterSlice(ref CabacEngine engine, ReadOnlySpan<byte> rawByteSequencePayload, int address, int baseContext)
    {
        BeginMacroblock(address);
        FinishMacroblock(ref engine, rawByteSequencePayload, address, ReadMacroblockTypeInInterSlice(ref engine, baseContext));
    }

    /// <summary>Reads the coded block pattern, the quantiser change and the residual of an inter macroblock whose motion has been read.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="allow8x8">Whether the macroblock's partitions are all at least 8x8, so it may use the 8x8 transform.</param>
    internal void ReadInterResidual(ref CabacEngine engine, bool allow8x8)
    {
        var left = H264ContextAdaptiveBinaryArithmeticCodingNeighbours.Left(Picture, Macroblock, _slice);
        var top = H264ContextAdaptiveBinaryArithmeticCodingNeighbours.Top(Picture, Macroblock, _slice);
        ReadCodedBlockPattern(ref engine, left, top);
        Picture.CodedBlockPattern[Macroblock.Address] = (byte)(Macroblock.CodedBlockPatternLuma | (Macroblock.CodedBlockPatternChroma << CodedBlockPatternChromaShift));
        if (allow8x8 && PictureParameterSet.Transform8x8 && Macroblock.CodedBlockPatternLuma != 0)
        {
            Macroblock.Transform8x8 = engine.DecodeDecision(Transform8x8Context + H264ContextAdaptiveBinaryArithmeticCodingNeighbours.Transform8x8Increment(Picture, left, top)) != 0;
            Picture.Transform8x8[Macroblock.Address] = Macroblock.Transform8x8;
        }

        if (Macroblock.CodedBlockPatternLuma != 0 || Macroblock.CodedBlockPatternChroma != 0)
        {
            ReadQuantiserDelta(ref engine);
            ReadResidual(ref engine, left, top);
        }
        else
        {
            PreviousHadQuantiserDelta = false;
        }

        Picture.Quantiser[Macroblock.Address] = (sbyte)_quantizer;
    }

    /// <summary>Reads the part of mb_type that follows the prefix of an intra macroblock in a P or B slice (Table 9-37, contexts from 17 or 32).</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="baseContext">The first context.</param>
    /// <returns>The mb_type as it would be in an I slice, 0 to 25.</returns>
    private static int ReadMacroblockTypeInInterSlice(ref CabacEngine engine, int baseContext)
    {
        if (engine.DecodeDecision(baseContext) == 0)
        {
            return H264IntraMacroblockType.IntraNxN;
        }

        if (engine.DecodeTerminate() != 0)
        {
            return H264IntraMacroblockType.PulseCodeModulation;
        }

        var luma = engine.DecodeDecision(baseContext + 1);
        var chroma = 0;
        if (engine.DecodeDecision(baseContext + InterIntraChroma) != 0)
        {
            chroma = 1 + engine.DecodeDecision(baseContext + InterIntraChroma);
        }

        var mode = (engine.DecodeDecision(baseContext + InterIntraMode) << 1) | engine.DecodeDecision(baseContext + InterIntraMode);
        return 1 + mode + (ModesPerGroup * chroma) + (TypesPerLumaFlag * luma);
    }

    /// <summary>Clears what the neighbours of a macroblock will read from the macroblock before it is decoded.</summary>
    /// <param name="address">The macroblock's address.</param>
    private void BeginMacroblock(int address)
    {
        var macroblock = Macroblock;
        macroblock.Address = address;
        macroblock.X = address % Picture.MacroblockWidth;
        macroblock.Y = address / Picture.MacroblockWidth;
        macroblock.ClearCoefficients();
        Picture.SliceOfMacroblock[address] = _slice;
        Array.Clear(Picture.Counts, address * H264Picture.CountsPerMacroblock, H264Picture.CountsPerMacroblock);
        Picture.ClearMotion(address);
        Picture.CodedBlockPattern[address] = 0;
        Picture.ChromaModes[address] = 0;
        Picture.AverageFlags[address] = 0;
        macroblock.Neighbours = H264Availability.ForIntra(Picture, macroblock.X, macroblock.Y, _slice, PictureParameterSet.ConstrainedIntraPrediction);
    }

    /// <summary>Reads and reconstructs one macroblock of an I slice.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="rawByteSequencePayload">The slice's payload, for macroblocks of raw samples.</param>
    /// <param name="address">The macroblock's address.</param>
    void IH264ContextAdaptiveBinaryArithmeticCodingMacroblocks.DecodeMacroblock(ref CabacEngine engine, ReadOnlySpan<byte> rawByteSequencePayload, int address)
    {
        BeginMacroblock(address);
        var left = H264ContextAdaptiveBinaryArithmeticCodingNeighbours.Left(Picture, Macroblock, _slice);
        var top = H264ContextAdaptiveBinaryArithmeticCodingNeighbours.Top(Picture, Macroblock, _slice);
        FinishMacroblock(ref engine, rawByteSequencePayload, address, ReadMacroblockType(ref engine, left, top));
    }

    /// <summary>Reads the rest of an intra macroblock once its mb_type is known, and reconstructs it.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="rawByteSequencePayload">The slice's payload, for macroblocks of raw samples.</param>
    /// <param name="address">The macroblock's address.</param>
    /// <param name="type">The mb_type, 0 to 25.</param>
    private void FinishMacroblock(ref CabacEngine engine, ReadOnlySpan<byte> rawByteSequencePayload, int address, int type)
    {
        var macroblock = Macroblock;
        var left = H264ContextAdaptiveBinaryArithmeticCodingNeighbours.Left(Picture, macroblock, _slice);
        var top = H264ContextAdaptiveBinaryArithmeticCodingNeighbours.Top(Picture, macroblock, _slice);
        if (type == H264IntraMacroblockType.PulseCodeModulation)
        {
            ReadPulseCodeModulation(ref engine, rawByteSequencePayload);
            return;
        }

        ReadHeader(ref engine, type, left, top);
        Picture.Kinds[address] = macroblock.Kind;
        Picture.CodedBlockPattern[address] = (byte)(macroblock.CodedBlockPatternLuma | (macroblock.CodedBlockPatternChroma << CodedBlockPatternChromaShift));
        Picture.ChromaModes[address] = (byte)macroblock.ChromaMode;
        if (macroblock.Kind == H264MacroblockKind.Intra16x16 || macroblock.CodedBlockPatternLuma != 0 || macroblock.CodedBlockPatternChroma != 0)
        {
            ReadQuantiserDelta(ref engine);
            ReadResidual(ref engine, left, top);
        }
        else
        {
            PreviousHadQuantiserDelta = false;
        }

        Picture.Quantiser[address] = (sbyte)_quantizer;
        _reconstructor.Reconstruct(macroblock, _quantizer);
    }

    /// <summary>Reads mb_type of an I slice (Table 9-36).</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="left">The address of the left macroblock, or -1.</param>
    /// <param name="top">The address of the macroblock above, or -1.</param>
    /// <returns>The mb_type, 0 to 25.</returns>
    private int ReadMacroblockType(ref CabacEngine engine, int left, int top)
    {
        if (engine.DecodeDecision(MacroblockTypeBase + H264ContextAdaptiveBinaryArithmeticCodingNeighbours.MacroblockTypeIncrement(Picture, left, top)) == 0)
        {
            return H264IntraMacroblockType.IntraNxN;
        }

        if (engine.DecodeTerminate() != 0)
        {
            return H264IntraMacroblockType.PulseCodeModulation;
        }

        var luma = engine.DecodeDecision(MacroblockTypeLuma);
        var chroma = 0;
        if (engine.DecodeDecision(MacroblockTypeChroma) != 0)
        {
            chroma = 1 + engine.DecodeDecision(MacroblockTypeChromaDetail);
        }

        var mode = (engine.DecodeDecision(MacroblockTypeModeHigh) << 1) | engine.DecodeDecision(MacroblockTypeModeLow);
        return 1 + mode + (ModesPerGroup * chroma) + (TypesPerLumaFlag * luma);
    }

    /// <summary>Reads a macroblock of raw samples and starts the arithmetic decoder again after them.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="rawByteSequencePayload">The slice's payload.</param>
    /// <exception cref="InvalidDataException">The slice is cut short.</exception>
    private void ReadPulseCodeModulation(ref CabacEngine engine, ReadOnlySpan<byte> rawByteSequencePayload)
    {
        var reader = new MostSignificantBitReader(rawByteSequencePayload);
        reader.Seek(engine.BitPosition);
        H264PulseCodeModulationSamples.Read(Picture, Macroblock, ref reader);
        if (reader.IsOverrun)
        {
            throw new InvalidDataException("An H.264 slice is cut short.");
        }

        Picture.AverageFlags[Macroblock.Address] = H264ContextAdaptiveBinaryArithmeticCodingNeighbours.AllAverageFlags;
        PreviousHadQuantiserDelta = false;
        engine.Restart(reader.BitPosition);
    }

    /// <summary>Reads the macroblock header that follows mb_type.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="type">The mb_type.</param>
    /// <param name="left">The address of the left macroblock, or -1.</param>
    /// <param name="top">The address of the macroblock above, or -1.</param>
    /// <exception cref="NotSupportedException">The macroblock uses the 8x8 transform.</exception>
    private void ReadHeader(ref CabacEngine engine, int type, int left, int top)
    {
        if (type == H264IntraMacroblockType.IntraNxN)
        {
            ReadIntra4x4(ref engine, left, top);
            return;
        }

        H264IntraMacroblockType.ApplyIntra16x16(Picture, Macroblock, type);
        Macroblock.ChromaMode = ReadChromaMode(ref engine, left, top);
    }

    /// <summary>Reads the header of an Intra 4x4 macroblock: the prediction modes and the coded block pattern.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="left">The address of the left macroblock, or -1.</param>
    /// <param name="top">The address of the macroblock above, or -1.</param>
    /// <exception cref="NotSupportedException">The macroblock uses the 8x8 transform.</exception>
    private void ReadIntra4x4(ref CabacEngine engine, int left, int top)
    {
        var macroblock = Macroblock;
        macroblock.Kind = H264MacroblockKind.Intra4x4;
        macroblock.Transform8x8 = PictureParameterSet.Transform8x8
            && engine.DecodeDecision(Transform8x8Context + H264ContextAdaptiveBinaryArithmeticCodingNeighbours.Transform8x8Increment(Picture, left, top)) != 0;
        Picture.Transform8x8[macroblock.Address] = macroblock.Transform8x8;
        var blocks = macroblock.Transform8x8 ? H264IntraModes.Blocks8x8 : H264Layout.LumaBlocks;
        for (var block = 0; block < blocks; block++)
        {
            var predicted = H264IntraModes.Predict(Picture, macroblock, block);
            var mode = predicted;
            if (engine.DecodeDecision(PreviousIntraModeContext) == 0)
            {
                var remaining = 0;
                for (var bit = 0; bit < RemainingModeBits; bit++)
                {
                    remaining |= engine.DecodeDecision(RemainingIntraModeContext) << bit;
                }

                mode = remaining < predicted ? remaining : remaining + 1;
            }

            H264IntraModes.Store(Picture, macroblock, block, mode);
        }

        macroblock.ChromaMode = ReadChromaMode(ref engine, left, top);
        ReadCodedBlockPattern(ref engine, left, top);
    }

    /// <summary>Reads intra_chroma_pred_mode.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="left">The address of the left macroblock, or -1.</param>
    /// <param name="top">The address of the macroblock above, or -1.</param>
    /// <returns>The mode, 0 to 3.</returns>
    private int ReadChromaMode(ref CabacEngine engine, int left, int top)
    {
        if (engine.DecodeDecision(ChromaModeBase + H264ContextAdaptiveBinaryArithmeticCodingNeighbours.ChromaModeIncrement(Picture, left, top)) == 0)
        {
            return 0;
        }

        var mode = 1;
        while (mode < MaxChromaMode && engine.DecodeDecision(ChromaModeLater) != 0)
        {
            mode++;
        }

        return mode;
    }

    /// <summary>Reads coded_block_pattern.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="left">The address of the left macroblock, or -1.</param>
    /// <param name="top">The address of the macroblock above, or -1.</param>
    private void ReadCodedBlockPattern(ref CabacEngine engine, int left, int top)
    {
        var macroblock = Macroblock;
        macroblock.CodedBlockPatternLuma = 0;
        for (var group = 0; group < Groups; group++)
        {
            var increment = H264ContextAdaptiveBinaryArithmeticCodingNeighbours.CodedBlockPatternLumaIncrement(Picture, macroblock, group, left, top);
            macroblock.CodedBlockPatternLuma |= engine.DecodeDecision(CodedBlockPatternLumaBase + increment) << group;
        }

        macroblock.CodedBlockPatternChroma = 0;
        if (engine.DecodeDecision(CodedBlockPatternChromaBase + H264ContextAdaptiveBinaryArithmeticCodingNeighbours.CodedBlockPatternChromaIncrement(Picture, left, top, false)) == 0)
        {
            return;
        }

        macroblock.CodedBlockPatternChroma
            = 1 + engine.DecodeDecision(CodedBlockPatternChromaBase + H264ContextAdaptiveBinaryArithmeticCodingNeighbours.CodedBlockPatternChromaIncrement(Picture, left, top, true));
    }

    /// <summary>Reads mb_qp_delta and applies it.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <exception cref="InvalidDataException">The value is not valid.</exception>
    private void ReadQuantiserDelta(ref CabacEngine engine)
    {
        var count = 0;
        var context = QuantiserDeltaBase + (PreviousHadQuantiserDelta ? 1 : 0);
        while (engine.DecodeDecision(context) != 0)
        {
            count++;
            context = count == 1 ? QuantiserDeltaSecond : QuantiserDeltaLater;
            if (count > MaxQuantiserDeltaBinaryDecisions)
            {
                throw new InvalidDataException("An H.264 quantiser change is not valid.");
            }
        }

        var delta = (count & 1) != 0 ? (count + 1) >> 1 : -(count >> 1);
        PreviousHadQuantiserDelta = delta != 0;
        _quantizer = (_quantizer + delta + H264Layout.QuantiserRange) % H264Layout.QuantiserRange;
    }

    /// <summary>Reads the residual blocks of the macroblock.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="left">The address of the left macroblock, or -1.</param>
    /// <param name="top">The address of the macroblock above, or -1.</param>
    private void ReadResidual(ref CabacEngine engine, int left, int top)
    {
        var macroblock = Macroblock;
        Span<int> levels = stackalloc int[FullBlock];
        var zigzag = H264Tables.ZigZag4x4;
        var intra16 = macroblock.Kind == H264MacroblockKind.Intra16x16;
        if (intra16)
        {
            var increment = H264ContextAdaptiveBinaryArithmeticCodingNeighbours.AverageFlagIncrement(Picture, left, top, 0, true);
            if (H264ContextAdaptiveBinaryArithmeticCodingResidual.Read(ref engine, H264ContextAdaptiveBinaryArithmeticCodingResidual.LumaAverage, increment, FullBlock, levels) != 0)
            {
                Picture.AverageFlags[macroblock.Address] |= 1;
            }

            for (var scan = 0; scan < FullBlock; scan++)
            {
                macroblock.LumaAverage[zigzag[scan]] = levels[scan];
            }
        }

        ReadLuma(ref engine, levels, intra16);
        ReadChroma(ref engine, levels, left, top);
    }

    /// <summary>Reads the luma blocks.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="levels">A place to read the levels into.</param>
    /// <param name="intra16">Whether the macroblock is Intra 16x16, whose blocks hold AC levels only.</param>
    private void ReadLuma(ref CabacEngine engine, scoped Span<int> levels, bool intra16)
    {
        var macroblock = Macroblock;
        var zigzag = H264Tables.ZigZag4x4;
        var first = intra16 ? 1 : 0;
        var limit = intra16 ? H264Layout.DetailCoefficients : FullBlock;
        var category = intra16 ? H264ContextAdaptiveBinaryArithmeticCodingResidual.LumaDetail : H264ContextAdaptiveBinaryArithmeticCodingResidual.Luma4x4;
        if (macroblock.Transform8x8)
        {
            ReadLuma8x8(ref engine);
            return;
        }

        for (var block = 0; block < H264Layout.LumaBlocks; block++)
        {
            if ((macroblock.CodedBlockPatternLuma & (1 << (block / BlocksPerGroup))) == 0)
            {
                continue;
            }

            int column = H264Tables.BlockColumn[block];
            int row = H264Tables.BlockRow[block];
            var increment = H264ContextAdaptiveBinaryArithmeticCodingNeighbours.BlockFlagIncrement(Picture, macroblock, _slice, 0, H264Layout.BlocksPerRow, column, row);
            var count = H264ContextAdaptiveBinaryArithmeticCodingResidual.Read(ref engine, category, increment, limit, levels);
            Picture.Counts[(macroblock.Address * H264Picture.CountsPerMacroblock) + (row * H264Layout.BlocksPerRow) + column] = (byte)count;
            for (var scan = 0; scan < limit; scan++)
            {
                macroblock.Luma[(block * H264Layout.BlockSamples) + zigzag[scan + first]] = levels[scan];
            }
        }
    }

    /// <summary>Reads the luma blocks of a macroblock that uses the 8x8 transform.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    private void ReadLuma8x8(ref CabacEngine engine)
    {
        var macroblock = Macroblock;
        Span<int> levels = stackalloc int[LargeBlock];
        var zigzag = H264Tables.ZigZag8x8;
        for (var group = 0; group < Groups; group++)
        {
            if ((macroblock.CodedBlockPatternLuma & (1 << group)) == 0)
            {
                continue;
            }

            var count = H264ContextAdaptiveBinaryArithmeticCodingResidual.Read8x8(ref engine, levels);
            for (var scan = 0; scan < LargeBlock; scan++)
            {
                macroblock.Luma[(group * LargeBlock) + zigzag[scan]] = levels[scan];
            }

            // Neighbouring blocks see the whole 8x8 block as coded, so each of its four 4x4 blocks gets the count.
            for (var part = 0; part < BlocksPerGroup; part++)
            {
                var block = (group * BlocksPerGroup) + part;
                Picture.Counts[(macroblock.Address * H264Picture.CountsPerMacroblock) + (H264Tables.BlockRow[block] * H264Layout.BlocksPerRow) + H264Tables.BlockColumn[block]] = (byte)count;
            }
        }
    }

    /// <summary>Reads the chroma residual: the DC levels of both components, then the AC blocks.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="levels">A place to read the levels into.</param>
    /// <param name="left">The address of the left macroblock, or -1.</param>
    /// <param name="top">The address of the macroblock above, or -1.</param>
    private void ReadChroma(ref CabacEngine engine, scoped Span<int> levels, int left, int top)
    {
        var macroblock = Macroblock;
        if (macroblock.CodedBlockPatternChroma == 0)
        {
            return;
        }

        for (var component = 0; component < H264Layout.Components; component++)
        {
            var bit = H264ContextAdaptiveBinaryArithmeticCodingNeighbours.ChromaAverageFlagFirstBit + component;
            var increment = H264ContextAdaptiveBinaryArithmeticCodingNeighbours.AverageFlagIncrement(Picture, left, top, bit, macroblock.Kind != H264MacroblockKind.Inter);
            if (H264ContextAdaptiveBinaryArithmeticCodingResidual.Read(ref engine, H264ContextAdaptiveBinaryArithmeticCodingResidual.ChromaAverage, increment, ChromaAverageCoefficients, levels) != 0)
            {
                Picture.AverageFlags[macroblock.Address] |= (byte)(1 << bit);
            }

            for (var index = 0; index < ChromaAverageCoefficients; index++)
            {
                macroblock.ChromaAverage[(component * ChromaAverageCoefficients) + index] = levels[index];
            }
        }

        if (macroblock.CodedBlockPatternChroma >= ChromaWithDetail)
        {
            ReadChromaDetail(ref engine, levels);
        }
    }

    /// <summary>Reads the chroma AC blocks.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="levels">A place to read the levels into.</param>
    private void ReadChromaDetail(ref CabacEngine engine, scoped Span<int> levels)
    {
        var macroblock = Macroblock;
        var zigzag = H264Tables.ZigZag4x4;
        for (var component = 0; component < H264Layout.Components; component++)
        {
            for (var block = 0; block < H264Layout.ChromaBlocks; block++)
            {
                var index = (component * H264Layout.ChromaBlocks) + block;
                var first = H264Picture.ChromaCounts + (component * H264Layout.ChromaBlocks);
                var increment = H264ContextAdaptiveBinaryArithmeticCodingNeighbours.BlockFlagIncrement(
                    Picture,
                    macroblock,
                    _slice,
                    first,
                    H264Layout.ChromaBlocksPerRow,
                    block % H264Layout.ChromaBlocksPerRow,
                    block / H264Layout.ChromaBlocksPerRow);
                var count = H264ContextAdaptiveBinaryArithmeticCodingResidual.Read(
                    ref engine,
                    H264ContextAdaptiveBinaryArithmeticCodingResidual.ChromaDetail,
                    increment,
                    H264Layout.DetailCoefficients,
                    levels);
                Picture.Counts[(macroblock.Address * H264Picture.CountsPerMacroblock) + H264Picture.ChromaCounts + index] = (byte)count;
                for (var scan = 0; scan < H264Layout.DetailCoefficients; scan++)
                {
                    macroblock.ChromaDetail[(index * H264Layout.BlockSamples) + zigzag[scan + 1]] = levels[scan];
                }
            }
        }
    }
}
